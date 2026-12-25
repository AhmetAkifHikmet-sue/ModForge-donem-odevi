using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ModForge.Modules.Identity.Domain;
using ModForge.Platform.Options;

namespace ModForge.Modules.Identity.Application;

public sealed record RegisterRequest(string UserName, string Email, string Password, string? DisplayName, string? PreferredLanguage);
public sealed record LoginRequest(string EmailOrUserName, string Password, string? TwoFactorCode = null);
public sealed record RefreshTokenRequest(string RefreshToken);
public sealed record UpdateProfileRequest(string DisplayName, string? Bio, string? AvatarUrl, string PreferredLanguage, bool ShowAdultContent);
public sealed record CreateApiKeyRequest(string Name, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAtUtc);
public sealed record EnableTwoFactorResponse(string SecretKey, string OtpAuthUri);
public sealed record VerifyTwoFactorRequest(string Code);
public sealed record LinkExternalAccountRequest(string Provider, string ExternalUserId, string? DisplayHandle);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record AdminCreateUserRequest(string UserName, string Email, string Password, string? DisplayName, string? Role, string? PreferredLanguage);
public sealed record AdminUpdateUserRequest(string DisplayName, string? Role, bool IsVerifiedAuthor, bool IsActive, bool IsBanned, DateTimeOffset? BannedUntilUtc);
public sealed record AdminUserResponse(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    string PreferredLanguage,
    bool IsVerifiedAuthor,
    bool IsActive,
    bool IsBanned,
    DateTimeOffset? BannedUntilUtc,
    bool IsDeleted,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAtUtc,
    UserProfileResponse User);

public sealed record UserProfileResponse(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    string? Bio,
    string? AvatarUrl,
    string PreferredLanguage,
    bool ShowAdultContent,
    bool IsVerifiedAuthor,
    bool IsTwoFactorEnabled,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc);

public sealed record ApiKeyResponse(
    Guid Id,
    string Name,
    string Prefix,
    IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? LastUsedAtUtc,
    bool IsRevoked);

public sealed record CreatedApiKeyResponse(ApiKeyResponse Key, string PlainTextKey);

public sealed record ExternalAccountResponse(Guid Id, string Provider, string ExternalUserId, string? DisplayHandle, DateTimeOffset LinkedAtUtc);

public static class TokenCrypto
{
    private static readonly byte[] FallbackKey = RandomNumberGenerator.GetBytes(32);

    public static byte[] GetJwtSigningKeyBytes(JwtOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SigningKey) && options.SigningKey.Length >= 32)
        {
            return Encoding.UTF8.GetBytes(options.SigningKey);
        }

        return FallbackKey;
    }

    public static string GenerateOpaqueToken(int byteLength = 32)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    public static string ComputeSha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(bytes);
    }
}

public sealed class JwtTokenGenerator(IOptions<JwtOptions> jwtOptions)
{
    public (string Token, DateTimeOffset ExpiresAtUtc) CreateAccessToken(
        ApplicationUser user,
        IReadOnlyList<string> roles,
        DateTimeOffset nowUtc)
    {
        var settings = jwtOptions.Value;
        var key = new SymmetricSecurityKey(TokenCrypto.GetJwtSigningKeyBytes(settings));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = nowUtc.AddMinutes(settings.AccessTokenMinutes > 0 ? settings.AccessTokenMinutes : 30);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName ?? string.Empty),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new("display_name", user.DisplayName),
            new("lang", user.PreferredLanguage),
            new("nsfw", user.ShowAdultContent ? "true" : "false")
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var descriptor = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            notBefore: nowUtc.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        var handler = new JwtSecurityTokenHandler();
        return (handler.WriteToken(descriptor), expiresAt);
    }
}

public static class TotpHelper
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string GenerateBase32Secret(int byteLength = 20)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return ToBase32(bytes);
    }

    public static bool ValidateCode(string base32Secret, string code, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code) || code.Length != 6)
        {
            return false;
        }

        var keyBytes = FromBase32(base32Secret);
        var currentStep = nowUtc.ToUnixTimeSeconds() / 30;

        for (long offset = -1; offset <= 1; offset++)
        {
            var expected = ComputeTotp(keyBytes, currentStep + offset);
            if (string.Equals(expected, code.Trim(), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string ComputeTotp(byte[] key, long timestep)
    {
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, timestep);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
            | ((hash[offset + 1] & 0xFF) << 16)
            | ((hash[offset + 2] & 0xFF) << 8)
            | (hash[offset + 3] & 0xFF);
        var otp = binary % 1_000_000;
        return otp.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ToBase32(byte[] data)
    {
        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = data[0];
        var next = 1;
        var bitsLeft = 8;

        while (bitsLeft > 0 || next < data.Length)
        {
            if (bitsLeft < 5)
            {
                if (next < data.Length)
                {
                    buffer = (buffer << 8) | data[next++];
                    bitsLeft += 8;
                }
                else
                {
                    var pad = 5 - bitsLeft;
                    buffer <<= pad;
                    bitsLeft += pad;
                }
            }

            var index = 0x1F & (buffer >> (bitsLeft - 5));
            bitsLeft -= 5;
            output.Append(Base32Alphabet[index]);
        }

        return output.ToString();
    }

    private static byte[] FromBase32(string input)
    {
        var clean = input.Trim().Replace(" ", string.Empty).TrimEnd('=').ToUpperInvariant();
        var bytes = new List<byte>(clean.Length * 5 / 8);
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var ch in clean)
        {
            var value = Base32Alphabet.IndexOf(ch);
            if (value < 0)
            {
                continue;
            }

            buffer = (buffer << 5) | value;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bytes.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }

        return [.. bytes];
    }
}
