using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Identity.Domain;
using ModForge.Modules.Identity.Infrastructure;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Identity.Application;

public interface IIdentityService
{
    Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<Result<AuthResponse>> AdminLoginAsync(LoginRequest request, string clientIp, CancellationToken cancellationToken = default);
    Task<Result<AuthResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
    Task<Result> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);
    Task<Result<UserProfileResponse>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<UserProfileResponse>> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken = default);
    Task<Result<EnableTwoFactorResponse>> BeginEnableTwoFactorAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result> VerifyAndEnableTwoFactorAsync(Guid userId, VerifyTwoFactorRequest request, CancellationToken cancellationToken = default);
    Task<Result<CreatedApiKeyResponse>> CreateApiKeyAsync(Guid userId, CreateApiKeyRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<ApiKeyResponse>>> ListApiKeysAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result> RevokeApiKeyAsync(Guid userId, Guid apiKeyId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<ExternalAccountResponse>>> ListExternalAccountsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<ExternalAccountResponse>> LinkExternalAccountAsync(Guid userId, LinkExternalAccountRequest request, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<AdminUserResponse>>> AdminListUsersAsync(string? query, bool includeDeleted, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<AdminUserResponse>> AdminCreateUserAsync(AdminCreateUserRequest request, CancellationToken cancellationToken = default);
    Task<Result<AdminUserResponse>> AdminUpdateUserAsync(Guid targetUserId, AdminUpdateUserRequest request, CancellationToken cancellationToken = default);
    Task<Result<AdminUserResponse>> AdminToggleUserActiveAsync(Guid actorUserId, Guid targetUserId, CancellationToken cancellationToken = default);
    Task<Result> AdminDeleteUserAsync(Guid actorUserId, Guid targetUserId, CancellationToken cancellationToken = default);
}

public sealed class IdentityService(
    UserManager<ApplicationUser> userManager,
    IdentityDbContext dbContext,
    JwtTokenGenerator tokenGenerator,
    IOutboxWriter outboxWriter,
    IOptions<JwtOptions> jwtOptions,
    IClock clock,
    ILocalizer localizer,
    ILogger<IdentityService> logger,
    IActivityAuditService? activityAudit = null) : IIdentityService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    private const string ApiKeyPrefix = "mf_";
    private static readonly HashSet<string> SupportedOAuthProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "google", "discord", "steam"
    };

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Result.Failure<AuthResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var existingEmail = await userManager.FindByEmailAsync(request.Email.Trim());
        if (existingEmail is not null)
        {
            return Result.Failure<AuthResponse>(Error.Conflict("auth.email_exists", localizer.Get("auth.email_exists")));
        }

        var existingName = await userManager.FindByNameAsync(request.UserName.Trim());
        if (existingName is not null)
        {
            return Result.Failure<AuthResponse>(Error.Conflict("auth.username_exists", localizer.Get("auth.username_exists")));
        }

        var language = SupportedLanguages.All.Contains(request.PreferredLanguage ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            ? request.PreferredLanguage!.ToLowerInvariant()
            : SupportedLanguages.Turkish;

        var now = clock.UtcNow;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.UserName.Trim(),
            Email = request.Email.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? request.UserName.Trim() : request.DisplayName.Trim(),
            PreferredLanguage = language,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var message = string.Join("; ", createResult.Errors.Select(e => e.Description));
            return Result.Failure<AuthResponse>(Error.Validation("auth.register_failed", message));
        }

        await userManager.AddToRoleAsync(user, ModRoles.Member);
        await outboxWriter.EnqueueAsync(
            new UserRegisteredIntegrationEvent(Guid.NewGuid(), now, user.Id, user.UserName, user.Email, language),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Auth,
            "auth.register",
            ActorUserId: user.Id,
            ActorUserName: user.UserName,
            ActorEmail: user.Email,
            ActorRole: ModRoles.Member,
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Registered account ({user.UserName}) with language '{language}'."), cancellationToken);

        logger.LogInformation("Registered new user {UserId} ({UserName}).", user.Id, user.UserName);
        return Result.Success(await IssueTokensAsync(user, [ModRoles.Member], cancellationToken));
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var identifier = request.EmailOrUserName?.Trim() ?? string.Empty;
        var user = await userManager.FindByEmailAsync(identifier) ?? await userManager.FindByNameAsync(identifier);
        if (user is null)
        {
            await _audit.RecordAsync(new AuditActivityRecord(
                AuditCategory.Auth,
                "auth.login.failed",
                ActorUserName: identifier,
                TargetType: "Session",
                TargetId: identifier,
                Summary: $"Login failed for '{identifier}': user not found.",
                IsSuccess: false), cancellationToken);
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_credentials", localizer.Get("auth.invalid_credentials")));
        }

        var isPasswordValid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!isPasswordValid)
        {
            await _audit.RecordAsync(new AuditActivityRecord(
                AuditCategory.Auth,
                "auth.login.failed",
                ActorUserId: user.Id,
                ActorUserName: user.UserName,
                ActorEmail: user.Email,
                TargetType: "Session",
                TargetId: user.Id.ToString(),
                TargetTitle: user.DisplayName,
                Summary: "Login failed: invalid password.",
                IsSuccess: false), cancellationToken);
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_credentials", localizer.Get("auth.invalid_credentials")));
        }

        if (user.IsTwoFactorConfigured && !string.IsNullOrWhiteSpace(user.TotpSecretProtected))
        {
            if (string.IsNullOrWhiteSpace(request.TwoFactorCode)
                || !TotpHelper.ValidateCode(user.TotpSecretProtected, request.TwoFactorCode, clock.UtcNow))
            {
                await _audit.RecordAsync(new AuditActivityRecord(
                    AuditCategory.Auth,
                    "auth.login.failed",
                    ActorUserId: user.Id,
                    ActorUserName: user.UserName,
                    ActorEmail: user.Email,
                    TargetType: "Session",
                    TargetId: user.Id.ToString(),
                    TargetTitle: user.DisplayName,
                    Summary: "Login failed: invalid 2FA code.",
                    IsSuccess: false), cancellationToken);
                return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_2fa", localizer.Get("auth.invalid_2fa")));
            }
        }

        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        if (roles.Contains(ModRoles.Admin, StringComparer.OrdinalIgnoreCase))
        {
            await _audit.RecordAsync(new AuditActivityRecord(
                AuditCategory.Auth,
                "auth.login.failed",
                ActorUserId: user.Id,
                ActorUserName: user.UserName,
                ActorEmail: user.Email,
                ActorRole: ModRoles.Admin,
                TargetType: "Session",
                TargetId: user.Id.ToString(),
                TargetTitle: user.DisplayName,
                Summary: "Admin account attempted login on standard user endpoint.",
                IsSuccess: false), cancellationToken);
            return Result.Failure<AuthResponse>(Error.Forbidden("auth.admin_portal_required", localizer.Get("auth.admin_portal_required")));
        }

        if (!user.IsActive || user.IsDeleted)
        {
            await _audit.RecordAsync(new AuditActivityRecord(
                AuditCategory.Auth,
                "auth.login.failed",
                ActorUserId: user.Id,
                ActorUserName: user.UserName,
                ActorEmail: user.Email,
                ActorRole: roles.FirstOrDefault(),
                TargetType: "Session",
                TargetId: user.Id.ToString(),
                TargetTitle: user.DisplayName,
                Summary: "Login blocked: account disabled or deleted.",
                IsSuccess: false), cancellationToken);
            return Result.Failure<AuthResponse>(Error.Forbidden("auth.account_disabled", localizer.Get("auth.account_disabled")));
        }

        if (user.IsBanned && (user.BannedUntilUtc is null || user.BannedUntilUtc > clock.UtcNow))
        {
            await _audit.RecordAsync(new AuditActivityRecord(
                AuditCategory.Auth,
                "auth.login.failed",
                ActorUserId: user.Id,
                ActorUserName: user.UserName,
                ActorEmail: user.Email,
                ActorRole: roles.FirstOrDefault(),
                TargetType: "Session",
                TargetId: user.Id.ToString(),
                TargetTitle: user.DisplayName,
                Summary: "Login blocked: account is banned.",
                IsSuccess: false), cancellationToken);
            return Result.Failure<AuthResponse>(Error.Forbidden("auth.banned", localizer.Get("auth.banned")));
        }

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Auth,
            "auth.login.success",
            ActorUserId: user.Id,
            ActorUserName: user.UserName,
            ActorEmail: user.Email,
            ActorRole: roles.FirstOrDefault() ?? ModRoles.Member,
            TargetType: "Session",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"User '{user.UserName}' signed in successfully."), cancellationToken);

        return Result.Success(await IssueTokensAsync(user, roles, cancellationToken));
    }

    public async Task<Result<AuthResponse>> AdminLoginAsync(
        LoginRequest request,
        string clientIp,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = clock.UtcNow;
        var safeIp = string.IsNullOrWhiteSpace(clientIp) ? "unknown" : clientIp.Trim();
        var identifier = request.EmailOrUserName?.Trim() ?? string.Empty;
        var user = await userManager.FindByEmailAsync(identifier) ?? await userManager.FindByNameAsync(identifier);

        if (user is null)
        {
            await outboxWriter.EnqueueAsync(
                AdminLoginAuditIntegrationEvent.UnauthorizedEvent(null, identifier, safeIp, "User not found.", now),
                cancellationToken);
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_credentials", localizer.Get("auth.invalid_credentials")));
        }

        var isPasswordValid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!isPasswordValid)
        {
            await outboxWriter.EnqueueAsync(
                AdminLoginAuditIntegrationEvent.UnauthorizedEvent(user.Id, identifier, safeIp, "Invalid password.", now),
                cancellationToken);
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_credentials", localizer.Get("auth.invalid_credentials")));
        }

        if (user.IsTwoFactorConfigured && !string.IsNullOrWhiteSpace(user.TotpSecretProtected))
        {
            if (string.IsNullOrWhiteSpace(request.TwoFactorCode)
                || !TotpHelper.ValidateCode(user.TotpSecretProtected, request.TwoFactorCode, now))
            {
                await outboxWriter.EnqueueAsync(
                    AdminLoginAuditIntegrationEvent.UnauthorizedEvent(user.Id, identifier, safeIp, "Invalid 2FA code.", now),
                    cancellationToken);
                return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_2fa", localizer.Get("auth.invalid_2fa")));
            }
        }

        if (!user.IsActive || user.IsDeleted)
        {
            await outboxWriter.EnqueueAsync(
                AdminLoginAuditIntegrationEvent.UnauthorizedEvent(user.Id, identifier, safeIp, "Account disabled or deleted.", now),
                cancellationToken);
            return Result.Failure<AuthResponse>(Error.Forbidden("auth.account_disabled", localizer.Get("auth.account_disabled")));
        }

        if (user.IsBanned && (user.BannedUntilUtc is null || user.BannedUntilUtc > now))
        {
            await outboxWriter.EnqueueAsync(
                AdminLoginAuditIntegrationEvent.UnauthorizedEvent(user.Id, identifier, safeIp, "Account banned.", now),
                cancellationToken);
            return Result.Failure<AuthResponse>(Error.Forbidden("auth.banned", localizer.Get("auth.banned")));
        }

        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        if (!roles.Contains(ModRoles.Admin, StringComparer.OrdinalIgnoreCase))
        {
            await outboxWriter.EnqueueAsync(
                AdminLoginAuditIntegrationEvent.UnauthorizedEvent(user.Id, identifier, safeIp, "Non-admin role attempted admin portal login.", now),
                cancellationToken);
            return Result.Failure<AuthResponse>(Error.Forbidden("auth.admin_only", localizer.Get("auth.admin_only")));
        }

        await outboxWriter.EnqueueAsync(
            AdminLoginAuditIntegrationEvent.SuccessEvent(user.Id, identifier, safeIp, now),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Auth,
            "auth.admin_login.success",
            ActorUserId: user.Id,
            ActorUserName: user.UserName,
            ActorEmail: user.Email,
            ActorRole: ModRoles.Admin,
            TargetType: "AdminPortal",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Admin '{user.UserName}' signed in from IP {safeIp}.",
            ClientIp: safeIp), cancellationToken);

        return Result.Success(await IssueTokensAsync(user, roles, cancellationToken));
    }

    public async Task<Result<AuthResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_token", localizer.Get("auth.invalid_token")));
        }

        var hash = TokenCrypto.ComputeSha256Hex(request.RefreshToken);
        var token = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);

        if (token is null || token.RevokedAtUtc is not null || token.ExpiresAtUtc <= clock.UtcNow)
        {
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_token", localizer.Get("auth.invalid_token")));
        }

        var user = await userManager.FindByIdAsync(token.UserId.ToString());
        if (user is null || !user.IsActive || user.IsDeleted || (user.IsBanned && (user.BannedUntilUtc is null || user.BannedUntilUtc > clock.UtcNow)))
        {
            return Result.Failure<AuthResponse>(Error.Unauthorized("auth.invalid_token", localizer.Get("auth.invalid_token")));
        }

        token.RevokedAtUtc = clock.UtcNow;
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        var issued = await IssueTokensAsync(user, roles, cancellationToken);
        token.ReplacedByTokenHash = TokenCrypto.ComputeSha256Hex(issued.RefreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(issued);
    }

    public async Task<Result> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.CurrentPassword) || string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return Result.Failure(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDeleted)
        {
            return Result.Failure(Error.NotFound("auth.user_not_found", "User not found."));
        }

        var changeResult = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!changeResult.Succeeded)
        {
            var detail = string.Join("; ", changeResult.Errors.Select(e => e.Description));
            return Result.Failure(Error.Validation("auth.password_change_failed", detail));
        }

        await RevokeAllRefreshTokensAsync(userId, clock.UtcNow, cancellationToken);
        user.UpdatedAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "user.password_changed",
            ActorUserId: user.Id,
            ActorUserName: user.UserName,
            ActorEmail: user.Email,
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: "Password changed and existing refresh tokens revoked."), cancellationToken);
        return Result.Success();
    }

    public async Task<Result<UserProfileResponse>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<UserProfileResponse>(Error.NotFound("auth.user_not_found", "User not found."));
        }

        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        return Result.Success(MapProfile(user, roles));
    }

    public async Task<Result<UserProfileResponse>> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<UserProfileResponse>(Error.NotFound("auth.user_not_found", "User not found."));
        }

        var oldDisplay = user.DisplayName;
        var oldLang = user.PreferredLanguage;
        var oldAdult = user.ShowAdultContent;
        user.DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? user.DisplayName : request.DisplayName.Trim();
        user.Bio = request.Bio?.Trim();
        user.AvatarUrl = request.AvatarUrl?.Trim();
        user.ShowAdultContent = request.ShowAdultContent;
        user.PreferredLanguage = SupportedLanguages.All.Contains(request.PreferredLanguage, StringComparer.OrdinalIgnoreCase)
            ? request.PreferredLanguage.ToLowerInvariant()
            : user.PreferredLanguage;
        user.UpdatedAtUtc = clock.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "user.profile_updated",
            ActorUserId: user.Id,
            ActorUserName: user.UserName,
            ActorEmail: user.Email,
            ActorRole: roles.FirstOrDefault(),
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Profile updated (DisplayName: '{oldDisplay}' -> '{user.DisplayName}', Lang: '{oldLang}' -> '{user.PreferredLanguage}', AdultContent: {oldAdult} -> {user.ShowAdultContent})."), cancellationToken);
        return Result.Success(MapProfile(user, roles));
    }

    public async Task<Result<EnableTwoFactorResponse>> BeginEnableTwoFactorAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<EnableTwoFactorResponse>(Error.NotFound("auth.user_not_found", "User not found."));
        }

        var secret = TotpHelper.GenerateBase32Secret();
        user.TotpSecretProtected = secret;
        user.IsTwoFactorConfigured = false;
        user.UpdatedAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        var label = Uri.EscapeDataString($"ModForge:{user.Email}");
        var uri = $"otpauth://totp/{label}?secret={secret}&issuer=ModForge";
        return Result.Success(new EnableTwoFactorResponse(secret, uri));
    }

    public async Task<Result> VerifyAndEnableTwoFactorAsync(
        Guid userId,
        VerifyTwoFactorRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null || string.IsNullOrWhiteSpace(user.TotpSecretProtected))
        {
            return Result.Failure(Error.Validation("auth.invalid_2fa", localizer.Get("auth.invalid_2fa")));
        }

        if (!TotpHelper.ValidateCode(user.TotpSecretProtected, request.Code, clock.UtcNow))
        {
            return Result.Failure(Error.Validation("auth.invalid_2fa", localizer.Get("auth.invalid_2fa")));
        }

        user.IsTwoFactorConfigured = true;
        user.TwoFactorEnabled = true;
        user.UpdatedAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<CreatedApiKeyResponse>> CreateApiKeyAsync(
        Guid userId,
        CreateApiKeyRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<CreatedApiKeyResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var rawSecret = $"{ApiKeyPrefix}{TokenCrypto.GenerateOpaqueToken(24)}";
        var scopes = request.Scopes is { Count: > 0 } ? request.Scopes : ["mods:read", "files:download"];

        var entity = new ApiKey
        {
            UserId = userId,
            Name = request.Name.Trim(),
            Prefix = rawSecret[..11],
            KeyHash = TokenCrypto.ComputeSha256Hex(rawSecret),
            ScopesCsv = string.Join(',', scopes),
            CreatedAtUtc = clock.UtcNow,
            ExpiresAtUtc = request.ExpiresAtUtc
        };

        dbContext.ApiKeys.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new CreatedApiKeyResponse(
            new ApiKeyResponse(entity.Id, entity.Name, entity.Prefix, scopes, entity.CreatedAtUtc, entity.ExpiresAtUtc, null, false),
            rawSecret));
    }

    public async Task<Result<IReadOnlyList<ApiKeyResponse>>> ListApiKeysAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var keys = await dbContext.ApiKeys
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new ApiKeyResponse(
                x.Id,
                x.Name,
                x.Prefix,
                x.ScopesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries),
                x.CreatedAtUtc,
                x.ExpiresAtUtc,
                x.LastUsedAtUtc,
                x.RevokedAtUtc != null))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<ApiKeyResponse>>(keys);
    }

    public async Task<Result> RevokeApiKeyAsync(Guid userId, Guid apiKeyId, CancellationToken cancellationToken = default)
    {
        var key = await dbContext.ApiKeys.FirstOrDefaultAsync(x => x.Id == apiKeyId && x.UserId == userId, cancellationToken);
        if (key is null)
        {
            return Result.Failure(Error.NotFound("apikey.not_found", "API key not found."));
        }

        key.RevokedAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<ExternalAccountResponse>>> ListExternalAccountsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var items = await dbContext.ExternalAccountLinks
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Provider)
            .Select(x => new ExternalAccountResponse(x.Id, x.Provider, x.ExternalUserId, x.DisplayHandle, x.LinkedAtUtc))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<ExternalAccountResponse>>(items);
    }

    public async Task<Result<ExternalAccountResponse>> LinkExternalAccountAsync(
        Guid userId,
        LinkExternalAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!SupportedOAuthProviders.Contains(request.Provider) || string.IsNullOrWhiteSpace(request.ExternalUserId))
        {
            return Result.Failure<ExternalAccountResponse>(Error.Validation("oauth.invalid_provider", "Unsupported OAuth provider."));
        }

        var provider = request.Provider.ToLowerInvariant();
        var exists = await dbContext.ExternalAccountLinks
            .AnyAsync(x => x.Provider == provider && x.ExternalUserId == request.ExternalUserId.Trim(), cancellationToken);
        if (exists)
        {
            return Result.Failure<ExternalAccountResponse>(Error.Conflict("oauth.already_linked", "External account already linked."));
        }

        var entity = new ExternalAccountLink
        {
            UserId = userId,
            Provider = provider,
            ExternalUserId = request.ExternalUserId.Trim(),
            DisplayHandle = request.DisplayHandle?.Trim(),
            LinkedAtUtc = clock.UtcNow
        };

        dbContext.ExternalAccountLinks.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new ExternalAccountResponse(entity.Id, entity.Provider, entity.ExternalUserId, entity.DisplayHandle, entity.LinkedAtUtc));
    }

    public async Task<Result<PagedResponse<AdminUserResponse>>> AdminListUsersAsync(
        string? query,
        bool includeDeleted,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var usersQuery = dbContext.Users.AsNoTracking();
        if (!includeDeleted)
        {
            usersQuery = usersQuery.Where(u => !u.IsDeleted);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            usersQuery = usersQuery.Where(u =>
                (u.UserName != null && u.UserName.ToLower().Contains(term))
                || (u.Email != null && u.Email.ToLower().Contains(term))
                || u.DisplayName.ToLower().Contains(term));
        }

        var total = await usersQuery.LongCountAsync(cancellationToken);
        var users = await usersQuery
            .OrderByDescending(u => u.CreatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var userIds = users.Select(u => u.Id).ToArray();
        var roleRows = userIds.Length == 0
            ? []
            : await (
                from ur in dbContext.UserRoles.AsNoTracking()
                join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where userIds.Contains(ur.UserId)
                select new { ur.UserId, RoleName = r.Name ?? string.Empty }
            ).ToListAsync(cancellationToken);

        var roleLookup = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.RoleName)]);

        var items = users.Select(u => MapAdminUser(u, roleLookup.TryGetValue(u.Id, out var r) ? r : [])).ToList();
        return Result.Success(new PagedResponse<AdminUserResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<AdminUserResponse>> AdminCreateUserAsync(
        AdminCreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Result.Failure<AdminUserResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        if (await userManager.FindByEmailAsync(request.Email.Trim()) is not null)
        {
            return Result.Failure<AdminUserResponse>(Error.Conflict("auth.email_exists", localizer.Get("auth.email_exists")));
        }

        if (await userManager.FindByNameAsync(request.UserName.Trim()) is not null)
        {
            return Result.Failure<AdminUserResponse>(Error.Conflict("auth.username_exists", localizer.Get("auth.username_exists")));
        }

        var role = string.IsNullOrWhiteSpace(request.Role) ? ModRoles.Member : request.Role.Trim();
        if (!ModRoles.All.Contains(role, StringComparer.OrdinalIgnoreCase))
        {
            return Result.Failure<AdminUserResponse>(Error.Validation("auth.invalid_role", $"Invalid role: {role}"));
        }

        var canonicalRole = ModRoles.All.First(r => string.Equals(r, role, StringComparison.OrdinalIgnoreCase));
        var language = SupportedLanguages.All.Contains(request.PreferredLanguage ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            ? request.PreferredLanguage!.ToLowerInvariant()
            : SupportedLanguages.Turkish;

        var now = clock.UtcNow;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.UserName.Trim(),
            Email = request.Email.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? request.UserName.Trim() : request.DisplayName.Trim(),
            PreferredLanguage = language,
            EmailConfirmed = true,
            IsActive = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var detail = string.Join("; ", createResult.Errors.Select(e => e.Description));
            return Result.Failure<AdminUserResponse>(Error.Validation("auth.create_failed", detail));
        }

        await userManager.AddToRoleAsync(user, canonicalRole);
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "admin.user_created",
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Admin created user '{user.UserName}' ({user.Email}) with role '{canonicalRole}'."), cancellationToken);
        return Result.Success(MapAdminUser(user, roles));
    }

    public async Task<Result<AdminUserResponse>> AdminUpdateUserAsync(
        Guid targetUserId,
        AdminUpdateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<AdminUserResponse>(Error.NotFound("auth.user_not_found", "User not found."));
        }

        if (!string.IsNullOrWhiteSpace(request.DisplayName))
        {
            user.DisplayName = request.DisplayName.Trim();
        }

        user.IsVerifiedAuthor = request.IsVerifiedAuthor;
        user.IsActive = request.IsActive;
        user.IsBanned = request.IsBanned;
        user.BannedUntilUtc = request.BannedUntilUtc;
        user.UpdatedAtUtc = clock.UtcNow;

        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var canonicalRole = ModRoles.All.FirstOrDefault(r => string.Equals(r, request.Role.Trim(), StringComparison.OrdinalIgnoreCase));
            if (canonicalRole is null)
            {
                return Result.Failure<AdminUserResponse>(Error.Validation("auth.invalid_role", $"Invalid role: {request.Role}"));
            }

            var currentRoles = await userManager.GetRolesAsync(user);
            if (currentRoles.Count > 0)
            {
                await userManager.RemoveFromRolesAsync(user, currentRoles);
            }

            await userManager.AddToRoleAsync(user, canonicalRole);
        }

        if (!user.IsActive || user.IsBanned)
        {
            await RevokeAllRefreshTokensAsync(user.Id, clock.UtcNow, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "admin.user_updated",
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Admin updated user '{user.UserName}': Active={user.IsActive}, Banned={user.IsBanned}, VerifiedAuthor={user.IsVerifiedAuthor}, Roles=[{string.Join(',', roles)}]."), cancellationToken);
        return Result.Success(MapAdminUser(user, roles));
    }

    public async Task<Result<AdminUserResponse>> AdminToggleUserActiveAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            return Result.Failure<AdminUserResponse>(Error.Validation("admin.self_disable_forbidden", "Cannot deactivate your own account."));
        }

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == targetUserId && !u.IsDeleted, cancellationToken);
        if (user is null)
        {
            return Result.Failure<AdminUserResponse>(Error.NotFound("auth.user_not_found", "User not found."));
        }

        var now = clock.UtcNow;
        user.IsActive = !user.IsActive;
        user.UpdatedAtUtc = now;

        if (!user.IsActive)
        {
            await RevokeAllRefreshTokensAsync(user.Id, now, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "admin.user_toggled_active",
            ActorUserId: actorUserId,
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Admin set IsActive={user.IsActive} for user '{user.UserName}'."), cancellationToken);
        return Result.Success(MapAdminUser(user, roles));
    }

    public async Task<Result> AdminDeleteUserAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            return Result.Failure(Error.Validation("admin.self_delete_forbidden", "Cannot delete your own account."));
        }

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == targetUserId && !u.IsDeleted, cancellationToken);
        if (user is null)
        {
            return Result.Failure(Error.NotFound("auth.user_not_found", "User not found."));
        }

        var now = clock.UtcNow;
        user.IsDeleted = true;
        user.IsActive = false;
        user.DeletedAtUtc = now;
        user.UpdatedAtUtc = now;

        await RevokeAllRefreshTokensAsync(user.Id, now, cancellationToken);
        var activeKeys = await dbContext.ApiKeys
            .Where(k => k.UserId == user.Id && k.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        foreach (var key in activeKeys)
        {
            key.RevokedAtUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "admin.user_deleted",
            ActorUserId: actorUserId,
            TargetType: "User",
            TargetId: user.Id.ToString(),
            TargetTitle: user.DisplayName,
            Summary: $"Admin soft-deleted user '{user.UserName}' ({user.Email})."), cancellationToken);
        return Result.Success();
    }

    private async Task RevokeAllRefreshTokensAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var tokens = await dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        foreach (var token in tokens)
        {
            token.RevokedAtUtc = nowUtc;
        }
    }

    private static AdminUserResponse MapAdminUser(ApplicationUser user, IReadOnlyList<string> roles) =>
        new(
            user.Id,
            user.UserName ?? string.Empty,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.PreferredLanguage,
            user.IsVerifiedAuthor,
            user.IsActive,
            user.IsBanned,
            user.BannedUntilUtc,
            user.IsDeleted,
            roles,
            user.CreatedAtUtc,
            user.UpdatedAtUtc);

    private async Task<AuthResponse> IssueTokensAsync(
        ApplicationUser user,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var (accessToken, expiresAt) = tokenGenerator.CreateAccessToken(user, roles, now);
        var refreshPlain = TokenCrypto.GenerateOpaqueToken(32);

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = TokenCrypto.ComputeSha256Hex(refreshPlain),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(jwtOptions.Value.RefreshTokenDays > 0 ? jwtOptions.Value.RefreshTokenDays : 14)
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        return new AuthResponse(accessToken, refreshPlain, expiresAt, MapProfile(user, roles));
    }

    private static UserProfileResponse MapProfile(ApplicationUser user, IReadOnlyList<string> roles) =>
        new(
            user.Id,
            user.UserName ?? string.Empty,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.Bio,
            user.AvatarUrl,
            user.PreferredLanguage,
            user.ShowAdultContent,
            user.IsVerifiedAuthor,
            user.IsTwoFactorConfigured,
            roles,
            user.CreatedAtUtc);
}

public sealed class UserDirectoryService(
    IdentityDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IClock clock) : IUserDirectoryService
{
    public async Task<UserSummaryDto?> GetSummaryAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var map = await GetSummariesAsync([userId], cancellationToken);
        return map.TryGetValue(userId, out var summary) ? summary : null;
    }

    public async Task<IReadOnlyDictionary<Guid, UserSummaryDto>> GetSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, UserSummaryDto>();
        }

        var users = await dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToListAsync(cancellationToken);

        var userRoleRows = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where userIds.Contains(ur.UserId)
            select new { ur.UserId, RoleName = r.Name ?? string.Empty }
        ).ToListAsync(cancellationToken);

        var roleLookup = userRoleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.RoleName)]);

        return users.ToDictionary(
            u => u.Id,
            u => new UserSummaryDto(
                u.Id,
                u.UserName ?? string.Empty,
                u.DisplayName,
                u.AvatarUrl,
                u.IsVerifiedAuthor,
                u.IsBanned && (u.BannedUntilUtc is null || u.BannedUntilUtc > clock.UtcNow),
                u.PreferredLanguage,
                roleLookup.TryGetValue(u.Id, out var r) ? r : [],
                u.IsActive && !u.IsDeleted));
    }

    public async Task<IReadOnlyList<UserSummaryDto>> GetActiveSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var map = await GetSummariesAsync(userIds, cancellationToken);
        return map.Values
            .Where(u => u.IsActive && !u.IsBanned)
            .OrderBy(u => u.DisplayName)
            .ToList();
    }

    public async Task<bool> IsUserBannedAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .Where(x => x.Id == userId)
            .Select(x => new { x.IsBanned, x.BannedUntilUtc })
            .FirstOrDefaultAsync(cancellationToken);

        return user is not null && user.IsBanned && (user.BannedUntilUtc is null || user.BannedUntilUtc > clock.UtcNow);
    }

    public async Task SetBanStatusAsync(Guid userId, bool isBanned, DateTimeOffset? bannedUntilUtc, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            return;
        }

        user.IsBanned = isBanned;
        user.BannedUntilUtc = bannedUntilUtc;
        user.UpdatedAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task PromoteToModAuthorAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return;
        }

        if (!await userManager.IsInRoleAsync(user, ModRoles.ModAuthor))
        {
            await userManager.AddToRoleAsync(user, ModRoles.ModAuthor);
        }
    }
}

public sealed class ApiKeyValidator(
    IdentityDbContext dbContext,
    IClock clock) : IApiKeyValidator
{
    public async Task<ApiKeyValidationResult?> ValidateAsync(string rawApiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawApiKey))
        {
            return null;
        }

        var hash = TokenCrypto.ComputeSha256Hex(rawApiKey.Trim());
        var apiKey = await dbContext.ApiKeys.FirstOrDefaultAsync(x => x.KeyHash == hash, cancellationToken);
        if (apiKey is null || apiKey.RevokedAtUtc is not null)
        {
            return null;
        }

        if (apiKey.ExpiresAtUtc is not null && apiKey.ExpiresAtUtc <= clock.UtcNow)
        {
            return null;
        }

        var user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == apiKey.UserId, cancellationToken);
        if (user is null || !user.IsActive || user.IsDeleted || (user.IsBanned && (user.BannedUntilUtc is null || user.BannedUntilUtc > clock.UtcNow)))
        {
            return null;
        }

        var roles = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == user.Id
            select r.Name ?? string.Empty
        ).ToListAsync(cancellationToken);

        apiKey.LastUsedAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new ApiKeyValidationResult(
            user.Id,
            user.UserName ?? string.Empty,
            roles,
            apiKey.ScopesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries),
            apiKey.Id);
    }
}
