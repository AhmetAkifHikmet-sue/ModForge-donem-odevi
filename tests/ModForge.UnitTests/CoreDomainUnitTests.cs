using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModForge.Modules.Community;
using ModForge.Modules.Files.Application;
using ModForge.Modules.Files.Contracts;
using ModForge.Modules.Files.Infrastructure;
using ModForge.Modules.Identity.Application;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Identity.Domain;
using ModForge.Modules.Identity.Infrastructure;
using ModForge.Modules.ModManagerApi;
using ModForge.Modules.Mods.Contracts;
using ModForge.Modules.Monetization;
using ModForge.Modules.Monetization.Application;
using ModForge.Modules.Monetization.Domain;
using ModForge.Modules.Monetization.Infrastructure;
using ModForge.Platform.Audit;
using ModForge.Platform.Email;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.Platform.Security;
using ModForge.Platform.Storage;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Results;
using ModForge.SharedKernel.Text;
using NSubstitute;
using Xunit;

namespace ModForge.UnitTests;

public sealed class CoreDomainUnitTests
{
    [Fact]
    public void SlugGenerator_Should_Transliterate_Turkish_Characters()
    {
        var slug = SlugGenerator.Generate("Çelik Kılıç & Büyülü Zırh Pack!");
        Assert.Equal("celik-kilic-buyulu-zirh-pack", slug);
    }

    [Fact]
    public void Result_Pattern_Should_Enforce_Success_And_Failure_Invariants()
    {
        var ok = Result.Success("payload");
        Assert.True(ok.IsSuccess);
        Assert.Equal("payload", ok.Value);

        var fail = Result.Failure<string>(Error.NotFound("mod.not_found", "Not found"));
        Assert.True(fail.IsFailure);
        Assert.Equal(ErrorType.NotFound, fail.Error.Type);
        Assert.Throws<InvalidOperationException>(() => _ = fail.Value);
    }

    [Fact]
    public void HmacSigner_Should_Validate_Original_And_Reject_Tampered_Payload()
    {
        var signer = new HmacSigner(Options.Create(new SecurityOptions
        {
            HmacSigningKey = "test-signing-key-with-at-least-32-characters!!"
        }));

        var signature = signer.Sign("skyrim-se:mod1:file1:user1:999999");
        Assert.True(signer.Verify("skyrim-se:mod1:file1:user1:999999", signature));
        Assert.False(signer.Verify("skyrim-se:mod1:file1:user2:999999", signature));
    }

    [Fact]
    public async Task StubDevVirusScanner_Should_Flag_Eicar_Signature_As_Infected()
    {
        var scanner = new StubDevVirusScanner(NullLogger<StubDevVirusScanner>.Instance);
        const string eicar = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";

        await using var infectedStream = new MemoryStream(Encoding.ASCII.GetBytes(eicar));
        var infected = await scanner.ScanAsync(infectedStream, "test.zip", "abc");
        Assert.Equal(FileScanStatus.Infected, infected.Status);

        await using var cleanStream = new MemoryStream(Encoding.ASCII.GetBytes("harmless-mod-content"));
        var clean = await scanner.ScanAsync(cleanStream, "clean.zip", "def");
        Assert.Equal(FileScanStatus.Clean, clean.Status);
    }

    [Fact]
    public void TotpHelper_Should_Reject_Invalid_Code_And_Generate_Valid_Secret()
    {
        var secret = TotpHelper.GenerateBase32Secret();
        Assert.False(string.IsNullOrWhiteSpace(secret));
        Assert.False(TotpHelper.ValidateCode(secret, "000", DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task NxmProtocolService_Should_Generate_And_Verify_Signed_Uri()
    {
        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        var modId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var modLookup = Substitute.For<IModLookupService>();
        modLookup.GetFileByIdAsync(fileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(fileId, modId, "test.zip", "1.0.0", ModFileCategory.Main, "k", 10, "sha", FileScanStatus.Clean, true));
        modLookup.GetByIdAsync(modId, Arg.Any<CancellationToken>())
            .Returns(new ModLookupDto(modId, Guid.NewGuid(), "skyrim-se", "Skyrim", Guid.NewGuid(), "test-mod", "Test", "Sum", userId, "Author", false, true, false, null, 0, 0, 0, now, [], []));

        var fileDelivery = Substitute.For<IFileDeliveryService>();
        fileDelivery.CreateSignedDownloadLinkAsync(fileId, userId, Arg.Any<CancellationToken>())
            .Returns(new DownloadLinkDto("/api/v1/files/x/content", now.AddMinutes(10), "test.zip", 10, "sha"));

        var signer = new HmacSigner(Options.Create(new SecurityOptions { HmacSigningKey = "unit-test-hmac-key-minimum-32-bytes-long" }));
        var service = new NxmProtocolService(modLookup, fileDelivery, signer, Options.Create(new SecurityOptions { NxmTokenExpiryMinutes = 10 }), clock);

        var generated = await service.GenerateNxmLinkAsync(fileId, userId);
        Assert.True(generated.IsSuccess);
        Assert.StartsWith("nxm://skyrim-se/mods/", generated.Value.NxmUri);

        var expiresUnix = generated.Value.ExpiresAtUtc.ToUnixTimeSeconds();
        var resolved = await service.ResolveNxmDownloadAsync("skyrim-se", modId, fileId, generated.Value.Token, expiresUnix, userId);
        Assert.True(resolved.IsSuccess);

        var wrongUser = await service.ResolveNxmDownloadAsync("skyrim-se", modId, fileId, generated.Value.Token, expiresUnix, Guid.NewGuid());
        Assert.True(wrongUser.IsFailure);
        Assert.Equal(ErrorType.Forbidden, wrongUser.Error.Type);
    }

    [Fact]
    public async Task CommunityService_Endorse_Should_Require_Prior_Download()
    {
        var dbOptions = new DbContextOptionsBuilder<CommunityDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new CommunityDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var modId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var modLookup = Substitute.For<IModLookupService>();
        modLookup.GetByIdAsync(modId, Arg.Any<CancellationToken>())
            .Returns(new ModLookupDto(modId, Guid.NewGuid(), "skyrim-se", "Skyrim", Guid.NewGuid(), "m", "Mod", "S", Guid.NewGuid(), "A", false, true, false, null, 0, 0, 10, DateTimeOffset.UtcNow, [], []));

        var downloadHistory = Substitute.For<IDownloadHistoryLookup>();
        downloadHistory.HasUserDownloadedModAsync(userId, modId, Arg.Any<CancellationToken>()).Returns(false);

        var userDirectory = Substitute.For<IUserDirectoryService>();
        var localizer = Substitute.For<ILocalizer>();
        localizer.Get(Arg.Any<string>(), Arg.Any<string?>()).Returns("Download required");

        var service = new CommunityService(db, modLookup, downloadHistory, userDirectory, localizer);
        var blocked = await service.ToggleEndorsementAsync(modId, userId);
        Assert.True(blocked.IsFailure);
        Assert.Equal("community.download_required", blocked.Error.Code);

        downloadHistory.HasUserDownloadedModAsync(userId, modId, Arg.Any<CancellationToken>()).Returns(true);
        var allowed = await service.ToggleEndorsementAsync(modId, userId);
        Assert.True(allowed.IsSuccess);
        Assert.True(allowed.Value.IsEndorsed);
        Assert.Equal(11, allowed.Value.EndorsementCount);
    }

    [Fact]
    public async Task MonetizationService_TipAuthor_Should_Transfer_Points_Atomically()
    {
        var dbOptions = new DbContextOptionsBuilder<MonetizationDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new MonetizationDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var senderId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var modId = Guid.NewGuid();

        var modLookup = Substitute.For<IModLookupService>();
        modLookup.GetByIdAsync(modId, Arg.Any<CancellationToken>())
            .Returns(new ModLookupDto(modId, Guid.NewGuid(), "skyrim-se", "Skyrim", Guid.NewGuid(), "m", "Aurora", "S", authorId, "Author", false, true, false, null, 0, 0, 0, DateTimeOffset.UtcNow, [], []));

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.UtcNow);

        var service = new MonetizationService(db, modLookup, clock);
        await service.AwardPointsAsync(new AwardDonationPointsRequest(senderId, 500, "Bonus", null));

        var tipResult = await service.TipAuthorAsync(senderId, modId, 150);
        Assert.True(tipResult.IsSuccess);
        Assert.Equal(350, tipResult.Value.BalancePoints);

        var authorWallet = await service.GetWalletAsync(authorId);
        Assert.Equal(150, authorWallet.Value.BalancePoints);
    }

    [Fact]
    public async Task StubDevVirusScanner_Should_Block_Exe_And_Raw_Mz_While_Allowing_Plugin_Dll()
    {
        var scanner = new StubDevVirusScanner(NullLogger<StubDevVirusScanner>.Instance);

        await using var exeExtStream = new MemoryStream(Encoding.ASCII.GetBytes("benign"));
        var exeResult = await scanner.ScanAsync(exeExtStream, "installer.exe", "h1");
        Assert.Equal(FileScanStatus.Infected, exeResult.Status);

        byte[] mzBytes = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00];
        await using var disguisedPe = new MemoryStream(mzBytes);
        var disguisedResult = await scanner.ScanAsync(disguisedPe, "readme.txt", "h2");
        Assert.Equal(FileScanStatus.Infected, disguisedResult.Status);

        await using var pluginDll = new MemoryStream(mzBytes);
        var dllResult = await scanner.ScanAsync(pluginDll, "skse_plugin.dll", "h3");
        Assert.Equal(FileScanStatus.Clean, dllResult.Status);
    }

    [Theory]
    [InlineData("4242424242424242", "VISA", true)]
    [InlineData("5555555555554444", "MASTERCARD", true)]
    [InlineData("9792000000000003", "TROY", true)]
    [InlineData("4242424242424243", "VISA", false)]
    public void CardValidationHelper_Should_Validate_Luhn_And_Detect_Brands(string card, string expectedBrand, bool expectedLuhn)
    {
        Assert.Equal(expectedLuhn, CardValidationHelper.IsValidLuhn(card));
        Assert.Equal(expectedBrand, CardValidationHelper.DetectBrand(card));
    }

    [Fact]
    public void CardValidationHelper_Should_Validate_Expiry_And_Cvv()
    {
        var now = new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
        Assert.True(CardValidationHelper.IsValidExpiry("06/26", now));
        Assert.True(CardValidationHelper.IsValidExpiry("12/29", now));
        Assert.False(CardValidationHelper.IsValidExpiry("05/26", now));
        Assert.False(CardValidationHelper.IsValidExpiry("13/29", now));
        Assert.True(CardValidationHelper.IsValidCvv("123"));
        Assert.True(CardValidationHelper.IsValidCvv("1234"));
        Assert.False(CardValidationHelper.IsValidCvv("12"));
    }

    [Fact]
    public void RevenueSplitHelper_Should_Split_85_15_And_Distribute_Discount_Exactly()
    {
        var (creator, fee) = RevenueSplitHelper.Split(499, 85);
        Assert.Equal(424, creator);
        Assert.Equal(75, fee);
        Assert.Equal(499, creator + fee);

        var nets = RevenueSplitHelper.DistributeDiscount([499, 599, 699], 180);
        Assert.Equal(499 + 599 + 699 - 180, nets.Sum());
    }

    [Fact]
    public async Task CommerceService_PromoMaxUses_And_Refund_Clawback_Should_Be_Exact()
    {
        var dbOptions = new DbContextOptionsBuilder<MonetizationDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new MonetizationDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var now = new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        var creatorId = Guid.NewGuid();
        var buyer1 = Guid.NewGuid();
        var buyer2 = Guid.NewGuid();
        var modId = Guid.NewGuid();

        db.PromoCodes.Add(new PromoCode { Code = "ONCE20", DiscountPercent = 20, MaxUses = 1, UsedCount = 0, IsActive = true });
        await db.SaveChangesAsync();

        var modLookup = Substitute.For<IModLookupService>();
        modLookup.GetByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ModLookupDto>
            {
                [modId] = new ModLookupDto(modId, Guid.NewGuid(), "cyberpunk-2077", "Cyberpunk 2077", Guid.NewGuid(),
                    "paid-mod", "Paid Mod", "Sum", creatorId, "Elena", false, true, false, null, 0, 0, 0, now, [], [],
                    IsPaid: true, PriceCents: 1000)
            });

        var userDirectory = Substitute.For<IUserDirectoryService>();
        userDirectory.GetSummaryAsync(buyer1, Arg.Any<CancellationToken>())
            .Returns(new UserSummaryDto(buyer1, "buyer1", "Buyer One", null, false, false, "tr", [ModRoles.Member]));

        var outbox = Substitute.For<IOutboxWriter>();
        var email = Substitute.For<IEmailSender>();
        var gateway = new DemoPaymentGateway(clock);
        var opts = Options.Create(new MonetizationOptions { CreatorSharePercent = 85, Currency = "USD", MinPayoutCents = 1000 });

        var commerce = new CommerceService(db, modLookup, userDirectory, gateway, outbox, email, opts, clock);

        var pay1 = await commerce.CheckoutPayAsync(
            buyer1,
            new CheckoutPayRequest([new CheckoutCartItemRequest(OrderItemType.Mod, modId)], "4242424242424242", "Buyer One", "12/29", "424", "ONCE20"),
            "idem-key-1");
        Assert.True(pay1.IsSuccess);
        Assert.Equal(800, pay1.Value.TotalCents);
        Assert.Equal(680, pay1.Value.CreatorShareTotalCents);
        Assert.Equal(120, pay1.Value.PlatformFeeCents);

        var pay2 = await commerce.CheckoutPayAsync(
            buyer2,
            new CheckoutPayRequest([new CheckoutCartItemRequest(OrderItemType.Mod, modId)], "4242424242424242", "Buyer Two", "12/29", "424", "ONCE20"),
            "idem-key-2");
        Assert.True(pay2.IsFailure);
        Assert.Equal("monetization.promo_exhausted", pay2.Error.Code);

        var walletAfterSale = await db.CreatorWallets.AsNoTracking().SingleAsync(w => w.CreatorUserId == creatorId);
        Assert.Equal(680, walletAfterSale.AvailableBalanceCents);

        var refund = await commerce.AdminRefundOrderAsync(Guid.NewGuid(), pay1.Value.Id, new RefundOrderRequest("Customer request"));
        Assert.True(refund.IsSuccess);
        Assert.Equal(OrderStatus.Refunded, refund.Value.Status);

        var walletAfterRefund = await db.CreatorWallets.AsNoTracking().SingleAsync(w => w.CreatorUserId == creatorId);
        Assert.Equal(0, walletAfterRefund.AvailableBalanceCents);
        var license = await db.UserLibraries.AsNoTracking().SingleAsync(l => l.UserId == buyer1 && l.ModId == modId);
        Assert.True(license.IsRevoked);
    }

    [Fact]
    public async Task IdentityService_DualAuth_Should_Reject_Admin_And_Disabled_Users_On_User_Login()
    {
        var dbOptions = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new IdentityDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var now = DateTimeOffset.UtcNow;
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        var adminUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "adm", Email = "adm@example.com", DisplayName = "Adm", IsActive = true };
        var disabledUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "off", Email = "off@example.com", DisplayName = "Off", IsActive = false };

        var userStore = Substitute.For<IUserStore<ApplicationUser>>();
        var userManager = Substitute.For<UserManager<ApplicationUser>>(
            userStore, null, null, null, null, null, null, null, null);
        userManager.FindByEmailAsync("adm@example.com").Returns(adminUser);
        userManager.FindByEmailAsync("off@example.com").Returns(disabledUser);
        userManager.CheckPasswordAsync(adminUser, Arg.Any<string>()).Returns(true);
        userManager.CheckPasswordAsync(disabledUser, Arg.Any<string>()).Returns(true);
        userManager.GetRolesAsync(adminUser).Returns([ModRoles.Admin]);
        userManager.GetRolesAsync(disabledUser).Returns([ModRoles.Member]);

        var outbox = Substitute.For<IOutboxWriter>();
        var localizer = Substitute.For<ILocalizer>();
        localizer.Get(Arg.Any<string>(), Arg.Any<string?>()).Returns("msg");
        var jwtOpts = Options.Create(new JwtOptions { SigningKey = "test-jwt-signing-key-minimum-32-bytes!!" });
        var service = new IdentityService(userManager, db, new JwtTokenGenerator(jwtOpts), outbox, jwtOpts, clock, localizer, NullLogger<IdentityService>.Instance);

        var adminAttempt = await service.LoginAsync(new LoginRequest("adm@example.com", "pw"));
        Assert.True(adminAttempt.IsFailure);
        Assert.Equal("auth.admin_portal_required", adminAttempt.Error.Code);

        var disabledAttempt = await service.LoginAsync(new LoginRequest("off@example.com", "pw"));
        Assert.True(disabledAttempt.IsFailure);
        Assert.Equal("auth.account_disabled", disabledAttempt.Error.Code);
    }

    [Fact]
    public async Task CommunityService_GetRatingBreakdown_And_VerifiedDownload_Should_Work()
    {
        var dbOptions = new DbContextOptionsBuilder<CommunityDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new CommunityDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var modId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var parentComment = new ModComment { ModId = modId, UserId = buyerId, AuthorNameSnapshot = "Buyer", Body = "Great", Rating = 5 };
        db.Comments.AddRange(
            parentComment,
            new ModComment { ModId = modId, UserId = guestId, AuthorNameSnapshot = "Guest", Body = "Nice", Rating = 5 },
            new ModComment { ModId = modId, UserId = guestId, AuthorNameSnapshot = "Guest", Body = "Good", Rating = 4 },
            new ModComment { ModId = modId, UserId = guestId, AuthorNameSnapshot = "Guest", Body = "Okay", Rating = 3 },
            new ModComment { ModId = modId, UserId = guestId, AuthorNameSnapshot = "Guest", Body = "Buggy", Rating = 1 },
            new ModComment { ModId = modId, UserId = guestId, AuthorNameSnapshot = "Guest", Body = "No rating", Rating = null },
            new ModComment { ModId = modId, UserId = guestId, ParentCommentId = parentComment.Id, AuthorNameSnapshot = "Reply", Body = "Reply", Rating = 2 });
        await db.SaveChangesAsync();

        var modLookup = Substitute.For<IModLookupService>();
        var downloadHistory = Substitute.For<IDownloadHistoryLookup>();
        downloadHistory
            .GetUsersWhoDownloadedModAsync(modId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { buyerId });
        var userDirectory = Substitute.For<IUserDirectoryService>();
        var localizer = Substitute.For<ILocalizer>();

        var service = new CommunityService(db, modLookup, downloadHistory, userDirectory, localizer);

        var breakdown = await service.GetRatingBreakdownAsync(modId);
        Assert.True(breakdown.IsSuccess);
        Assert.Equal(5, breakdown.Value.ReviewCount);
        Assert.Equal(2, breakdown.Value.Star5);
        Assert.Equal(1, breakdown.Value.Star4);
        Assert.Equal(1, breakdown.Value.Star3);
        Assert.Equal(0, breakdown.Value.Star2);
        Assert.Equal(1, breakdown.Value.Star1);
        Assert.Equal(3.6, breakdown.Value.AverageRating);

        var emptyBreakdown = await service.GetRatingBreakdownAsync(Guid.NewGuid());
        Assert.True(emptyBreakdown.IsSuccess);
        Assert.Equal(0, emptyBreakdown.Value.ReviewCount);
        Assert.Equal(0.0, emptyBreakdown.Value.AverageRating);

        var comments = await service.ListCommentsAsync(modId);
        Assert.True(comments.IsSuccess);
        Assert.True(comments.Value.Single(c => c.Id == parentComment.Id).IsVerifiedDownload);
        Assert.All(comments.Value.Where(c => c.UserId == guestId), c => Assert.False(c.IsVerifiedDownload));
        await downloadHistory.Received(1)
            .GetUsersWhoDownloadedModAsync(modId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CommunityService_AddScreenshot_Should_Require_HttpUrl_And_Handle_Null_Caption()
    {
        var dbOptions = new DbContextOptionsBuilder<CommunityDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new CommunityDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var modId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var modLookup = Substitute.For<IModLookupService>();
        var downloadHistory = Substitute.For<IDownloadHistoryLookup>();
        var userDirectory = Substitute.For<IUserDirectoryService>();
        userDirectory.GetSummaryAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new UserSummaryDto(userId, "gamer", "Gamer", null, false, false, "tr", [ModRoles.Member]));
        var localizer = Substitute.For<ILocalizer>();
        localizer.Get(Arg.Any<string>(), Arg.Any<string?>()).Returns("Invalid");

        var service = new CommunityService(db, modLookup, downloadHistory, userDirectory, localizer);

        var jsResult = await service.AddScreenshotAsync(modId, userId, new AddScreenshotRequest("javascript:alert(1)", "xss"));
        Assert.True(jsResult.IsFailure);
        Assert.Equal("validation.failed", jsResult.Error.Code);

        var dataResult = await service.AddScreenshotAsync(modId, userId, new AddScreenshotRequest("data:text/html,<script>", "xss"));
        Assert.True(dataResult.IsFailure);

        var validResult = await service.AddScreenshotAsync(modId, userId, new AddScreenshotRequest("https://example.com/screen.png", null!));
        Assert.True(validResult.IsSuccess);
        Assert.Equal("https://example.com/screen.png", validResult.Value.ImageUrl);
        Assert.Equal(string.Empty, validResult.Value.Caption);
    }

    [Fact]
    public async Task CommunityService_UpdateBugStatus_Should_Reject_Undefined_Enum_Values()
    {
        var dbOptions = new DbContextOptionsBuilder<CommunityDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new CommunityDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var modId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var bug = new BugReport { ModId = modId, ReporterUserId = userId, ReporterNameSnapshot = "User", Title = "Crash", Description = "Steps" };
        db.BugReports.Add(bug);
        await db.SaveChangesAsync();

        var modLookup = Substitute.For<IModLookupService>();
        modLookup.IsAuthorOrCoAuthorAsync(modId, userId, "bugs", Arg.Any<CancellationToken>()).Returns(true);
        var downloadHistory = Substitute.For<IDownloadHistoryLookup>();
        var userDirectory = Substitute.For<IUserDirectoryService>();
        var localizer = Substitute.For<ILocalizer>();
        localizer.Get(Arg.Any<string>(), Arg.Any<string?>()).Returns("Forbidden");

        var service = new CommunityService(db, modLookup, downloadHistory, userDirectory, localizer);

        var invalid = await service.UpdateBugStatusAsync(bug.Id, userId, false, new UpdateBugStatusRequest((BugStatus)999));
        Assert.True(invalid.IsFailure);
        Assert.Equal("bug.invalid_status", invalid.Error.Code);

        var valid = await service.UpdateBugStatusAsync(bug.Id, userId, false, new UpdateBugStatusRequest(BugStatus.Fixed));
        Assert.True(valid.IsSuccess);
        Assert.Equal(BugStatus.Fixed, valid.Value.Status);
    }

    [Fact]
    public async Task FileService_PreviewArchiveAsync_Should_Return_Entries_And_Enforce_Guards()
    {
        var dbOptions = new DbContextOptionsBuilder<FilesDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new FilesDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var modId = Guid.NewGuid();
        var validFileId = Guid.NewGuid();
        var nonZipFileId = Guid.NewGuid();
        var infectedFileId = Guid.NewGuid();
        var corruptFileId = Guid.NewGuid();
        var nonSeekableFileId = Guid.NewGuid();
        var largeZipFileId = Guid.NewGuid();

        byte[] validZipBytes;
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                zip.CreateEntry("Data/");
                var readme = zip.CreateEntry("README.txt");
                await using (var writer = new StreamWriter(readme.Open(), Encoding.UTF8))
                {
                    await writer.WriteAsync("Hello ModForge");
                }

                var plugin = zip.CreateEntry("Data/mod.esp");
                await using (var writer = new StreamWriter(plugin.Open(), Encoding.UTF8))
                {
                    await writer.WriteAsync("ESP");
                }
            }

            validZipBytes = ms.ToArray();
        }

        byte[] largeZipBytes;
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                for (var i = 0; i < 505; i++)
                {
                    zip.CreateEntry($"files/item-{i:D4}.txt");
                }
            }

            largeZipBytes = ms.ToArray();
        }

        var modLookup = Substitute.For<IModLookupService>();
        modLookup.GetFileByIdAsync(validFileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(validFileId, modId, "cool-mod.zip", "1.0.0", ModFileCategory.Main, "valid.zip", validZipBytes.Length, "sha1", FileScanStatus.Clean, true));
        modLookup.GetFileByIdAsync(nonZipFileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(nonZipFileId, modId, "cool-mod.7z", "1.0.0", ModFileCategory.Main, "mod.7z", 12, "sha2", FileScanStatus.Clean, true));
        modLookup.GetFileByIdAsync(infectedFileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(infectedFileId, modId, "bad.zip", "1.0.0", ModFileCategory.Main, "bad.zip", 12, "sha3", FileScanStatus.Infected, true));
        modLookup.GetFileByIdAsync(corruptFileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(corruptFileId, modId, "corrupt.zip", "1.0.0", ModFileCategory.Main, "corrupt.zip", 16, "sha4", FileScanStatus.Clean, true));
        modLookup.GetFileByIdAsync(nonSeekableFileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(nonSeekableFileId, modId, "stream.zip", "1.0.0", ModFileCategory.Main, "stream.zip", validZipBytes.Length, "sha5", FileScanStatus.Clean, true));
        modLookup.GetFileByIdAsync(largeZipFileId, Arg.Any<CancellationToken>())
            .Returns(new ModFileLookupDto(largeZipFileId, modId, "large.zip", "1.0.0", ModFileCategory.Main, "large.zip", largeZipBytes.Length, "sha6", FileScanStatus.Clean, true));

        var storage = Substitute.For<IObjectStorageService>();
        storage.OpenReadAsync("valid.zip", Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Stream?>(new MemoryStream(validZipBytes)));
        storage.OpenReadAsync("corrupt.zip", Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Stream?>(new MemoryStream("not-a-zip-archive"u8.ToArray())));
        storage.OpenReadAsync("stream.zip", Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Stream?>(new NonSeekableReadStream(validZipBytes)));
        storage.OpenReadAsync("large.zip", Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Stream?>(new MemoryStream(largeZipBytes)));

        var localizer = Substitute.For<ILocalizer>();
        localizer.Get(Arg.Any<string>(), Arg.Any<string?>()).Returns(ci => ci.ArgAt<string>(0));

        var service = new FileService(
            db,
            modLookup,
            Substitute.For<IModEntitlementChecker>(),
            storage,
            Substitute.For<IVirusScanner>(),
            Substitute.For<IHmacSigner>(),
            Options.Create(new StorageOptions()),
            Options.Create(new SecurityOptions()),
            Substitute.For<IClock>(),
            localizer,
            NullLogger<FileService>.Instance);

        var ok = await service.PreviewArchiveAsync(validFileId);
        Assert.True(ok.IsSuccess);
        Assert.Equal("zip", ok.Value.Format);
        Assert.Equal(3, ok.Value.TotalEntries);
        Assert.False(ok.Value.IsTruncated);
        Assert.True(ok.Value.Entries[0].IsDirectory);
        Assert.Equal("Data/", ok.Value.Entries[0].Path);
        Assert.Contains(ok.Value.Entries, e => e.Path == "README.txt" && !e.IsDirectory && e.SizeBytes > 0);

        var nonSeekableOk = await service.PreviewArchiveAsync(nonSeekableFileId);
        Assert.True(nonSeekableOk.IsSuccess);
        Assert.Equal(3, nonSeekableOk.Value.TotalEntries);

        var truncated = await service.PreviewArchiveAsync(largeZipFileId);
        Assert.True(truncated.IsSuccess);
        Assert.Equal(505, truncated.Value.TotalEntries);
        Assert.True(truncated.Value.IsTruncated);
        Assert.Equal(500, truncated.Value.Entries.Count);

        var nonZip = await service.PreviewArchiveAsync(nonZipFileId);
        Assert.True(nonZip.IsFailure);
        Assert.Equal(ErrorType.Validation, nonZip.Error.Type);
        Assert.Equal("file.preview_unsupported", nonZip.Error.Code);

        var infected = await service.PreviewArchiveAsync(infectedFileId);
        Assert.True(infected.IsFailure);
        Assert.Equal(ErrorType.Forbidden, infected.Error.Type);
        Assert.Equal("file.infected", infected.Error.Code);

        var corrupt = await service.PreviewArchiveAsync(corruptFileId);
        Assert.True(corrupt.IsFailure);
        Assert.Equal(ErrorType.Validation, corrupt.Error.Type);
        Assert.Equal("file.invalid_archive", corrupt.Error.Code);
    }

    [Fact]
    public void OrderReceiptFormatter_Should_Render_Active_And_Refunded_License_Notices()
    {
        var buyerId = Guid.NewGuid();
        var modId = Guid.NewGuid();
        var paidAt = new DateTimeOffset(2026, 6, 15, 10, 30, 0, TimeSpan.Zero);
        var paidOrder = new OrderResponse(
            Guid.NewGuid(),
            buyerId,
            "MF-20260615-ABCD1234",
            OrderStatus.Paid,
            "USD",
            499,
            49,
            450,
            68,
            382,
            "MOD10",
            "Demo",
            "pay_ref_123",
            "VISA",
            "4242",
            paidAt,
            null,
            null,
            paidAt,
            [
                new OrderItemResponse(Guid.NewGuid(), OrderItemType.Mod, modId, "Hyperion Cyberware Expansion", Guid.NewGuid(), 499, 450, 382, 68)
            ]);

        var paidText = OrderReceiptFormatter.FormatText(paidOrder);
        Assert.Contains("MF-20260615-ABCD1234", paidText, StringComparison.Ordinal);
        Assert.Contains("Status: Paid", paidText, StringComparison.Ordinal);
        Assert.Contains(buyerId.ToString(), paidText, StringComparison.Ordinal);
        Assert.Contains("VISA", paidText, StringComparison.Ordinal);
        Assert.Contains("4242", paidText, StringComparison.Ordinal);
        Assert.Contains("pay_ref_123", paidText, StringComparison.Ordinal);
        Assert.Contains("MOD10", paidText, StringComparison.Ordinal);
        Assert.Contains("499 cents", paidText, StringComparison.Ordinal);
        Assert.Contains("450 cents", paidText, StringComparison.Ordinal);
        Assert.Contains("Hyperion Cyberware Expansion", paidText, StringComparison.Ordinal);
        Assert.Contains(modId.ToString(), paidText, StringComparison.Ordinal);
        Assert.Contains("Personal, non-transferable license", paidText, StringComparison.Ordinal);
        Assert.DoesNotContain("LICENSE REVOKED", paidText, StringComparison.Ordinal);

        var refundedOrder = paidOrder with
        {
            Status = OrderStatus.Refunded,
            RefundedAtUtc = paidAt.AddHours(2),
            RefundReason = "Customer requested refund"
        };

        var refundedText = OrderReceiptFormatter.FormatText(refundedOrder);
        Assert.Contains("Status: Refunded", refundedText, StringComparison.Ordinal);
        Assert.Contains("LICENSE REVOKED", refundedText, StringComparison.Ordinal);
        Assert.Contains("Customer requested refund", refundedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlatformActivityAuditService_Should_Track_Auth_Purchase_Change_And_Export_Csv()
    {
        var dbOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new PlatformDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var userId = Guid.NewGuid();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        currentUser.UserName.Returns("player_one");
        currentUser.Email.Returns("player1@modforge.local");
        currentUser.Roles.Returns([ModRoles.Member]);

        var httpAccessor = Substitute.For<Microsoft.AspNetCore.Http.IHttpContextAccessor>();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));

        var audit = new PlatformActivityAuditService(db, currentUser, httpAccessor, clock, NullLogger<PlatformActivityAuditService>.Instance);

        await audit.RecordAsync(new AuditActivityRecord(AuditCategory.Auth, "auth.login.success", TargetType: "Session", TargetId: userId.ToString(), Summary: "Signed in"));
        await audit.RecordAsync(new AuditActivityRecord(AuditCategory.Purchase, "order.completed", TargetType: "Order", TargetId: "MF-1001", TargetTitle: "Hyperion Pack", Summary: "Bought Hyperion Pack", AmountCents: 499, Currency: "USD"));
        await audit.RecordAsync(new AuditActivityRecord(AuditCategory.Change, "mod.updated", TargetType: "Mod", TargetId: Guid.NewGuid().ToString(), TargetTitle: "SkyUI SE", Summary: "Updated version 5.2 -> 5.3"));

        var summary = await audit.GetSummaryAsync();
        Assert.Equal(3, summary.TotalEvents);
        Assert.Equal(1, summary.AuthSuccessCount);
        Assert.Equal(1, summary.PurchaseCount);
        Assert.Equal(499, summary.TotalPurchaseVolumeCents);
        Assert.Equal(1, summary.ChangeCount);

        var purchasesOnly = await audit.ListAsync(new ActivityAuditQuery(Category: AuditCategory.Purchase), new ModForge.SharedKernel.Pagination.PagedRequest(1, 20));
        Assert.Single(purchasesOnly.Items);
        Assert.Equal("MF-1001", purchasesOnly.Items[0].TargetId);

        var csv = Encoding.UTF8.GetString(await audit.ExportCsvAsync(new ActivityAuditQuery()));
        Assert.Contains("auth.login.success", csv, StringComparison.Ordinal);
        Assert.Contains("order.completed", csv, StringComparison.Ordinal);
        Assert.Contains("mod.updated", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void NormalizePostgreSqlConnectionString_Should_Convert_Neon_Uri_To_Npgsql()
    {
        var uri = "postgresql://neondb_owner:p%40ssword123@ep-cool-dust.us-west-2.aws.neon.tech/neondb?sslmode=require";
        var normalized = DatabaseProviderExtensions.NormalizePostgreSqlConnectionString(uri);
        Assert.Contains("Host=ep-cool-dust.us-west-2.aws.neon.tech", normalized, StringComparison.Ordinal);
        Assert.Contains("Database=neondb", normalized, StringComparison.Ordinal);
        Assert.Contains("Username=neondb_owner", normalized, StringComparison.Ordinal);
        Assert.Contains("Password=p@ssword123", normalized, StringComparison.Ordinal);
        Assert.Contains("SSL Mode=Require", normalized, StringComparison.Ordinal);
    }

    [Fact]
    public void SplitSqlStatements_Should_Keep_Postgres_Dollar_Quoted_Blocks_Intact()
    {
        var pgOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql("Host=localhost;Database=modforge_test")
            .Options;
        using var db = new PlatformDbContext(pgOptions);
        var script = db.Database.GenerateCreateScript();

        var statements = DatabaseProviderExtensions.SplitSqlStatements(script).ToList();
        Assert.NotEmpty(statements);
        Assert.DoesNotContain(statements, s => s.Contains("DO $EF$", StringComparison.Ordinal) && !s.Contains("END $EF$;", StringComparison.Ordinal));
        Assert.Contains(statements, s => s.Contains("activity_audit_logs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CommerceService_CheckoutPay_SubscriptionPlan_Should_Activate_UserSubscription()
    {
        var dbOptions = new DbContextOptionsBuilder<MonetizationDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        await using var db = new MonetizationDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var premiumPlan = new SubscriptionPlan
        {
            Code = "premium",
            NameTr = "Premium",
            NameEn = "Premium",
            MaxSpeedKbps = 102400,
            MaxConcurrentDownloads = 10,
            CanBulkDownloadCollections = true,
            IsAdFree = true,
            MonthlyPriceCents = 699
        };
        db.Plans.Add(premiumPlan);
        await db.SaveChangesAsync();

        var userId = Guid.NewGuid();
        var modLookup = Substitute.For<IModLookupService>();
        var userDirectory = Substitute.For<IUserDirectoryService>();
        var paymentGateway = Substitute.For<IPaymentGateway>();
        paymentGateway.ProviderName.Returns("Demo");
        paymentGateway.ChargeAsync(Arg.Any<PaymentChargeRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PaymentChargeResult(true, "PAY-SUB-01", "VISA", "0366", null, null));

        var outbox = Substitute.For<IOutboxWriter>();
        var emailSender = Substitute.For<IEmailSender>();
        var clock = Substitute.For<IClock>();
        var now = new DateTimeOffset(2026, 12, 25, 18, 0, 0, TimeSpan.Zero);
        clock.UtcNow.Returns(now);

        var commerce = new CommerceService(
            db,
            modLookup,
            userDirectory,
            paymentGateway,
            outbox,
            emailSender,
            Options.Create(new MonetizationOptions { Currency = "USD", CreatorSharePercent = 80 }),
            clock);

        var payResult = await commerce.CheckoutPayAsync(
            userId,
            new CheckoutPayRequest(
                [new CheckoutCartItemRequest(OrderItemType.SubscriptionPlan, premiumPlan.Id)],
                "4532015112830366",
                "Test User",
                "12/28",
                "123"),
            "idem-plan-1");

        Assert.True(payResult.IsSuccess);
        Assert.Equal(699, payResult.Value.TotalCents);
        Assert.Equal(699, payResult.Value.PlatformFeeCents);
        Assert.Equal(0, payResult.Value.CreatorShareTotalCents);

        var monetization = new MonetizationService(db, modLookup, clock);
        var quota = await monetization.GetEffectiveQuotaAsync(userId);
        Assert.Equal("premium", quota.PlanCode);
        Assert.Equal(10, quota.MaxConcurrentDownloads);
        Assert.True(quota.CanBulkDownloadCollections);
    }

    private sealed class NonSeekableReadStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
