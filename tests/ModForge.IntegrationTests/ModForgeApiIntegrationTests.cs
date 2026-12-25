using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using ModForge.Modules.Collections;
using ModForge.Modules.Notifications;
using Xunit;

namespace ModForge.IntegrationTests;

public sealed class ModForgeApiIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _adminEmail = "admin-it@modforge.local";
    private readonly string _adminPassword = $"Adm!{Guid.NewGuid():N}9z";

    public ModForgeApiIntegrationTests(WebApplicationFactory<Program> factory)
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"modforge_it_{Guid.NewGuid():N}.db");
        var tempStorage = Path.Combine(Path.GetTempPath(), $"modforge_storage_{Guid.NewGuid():N}");

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Provider", "Sqlite");
            builder.UseSetting("Database:ConnectionString", $"Data Source={tempDb}");
            builder.UseSetting("Database:AutoCreateSchema", "true");
            builder.UseSetting("Database:SeedDemoData", "true");
            builder.UseSetting("Storage:Provider", "Local");
            builder.UseSetting("Storage:LocalBasePath", tempStorage);
            builder.UseSetting("Search:Provider", "DatabaseFallback");
            builder.UseSetting("VirusScan:Provider", "Stub");
            builder.UseSetting("Smtp:Provider", "Logging");
            builder.UseSetting("Seed:AdminEmail", _adminEmail);
            builder.UseSetting("Seed:AdminUserName", "admin_it");
            builder.UseSetting("Seed:AdminPassword", _adminPassword);
        });
    }

    [Fact]
    public void InMemoryPresenceTracker_Should_Track_MultiConnection_Transitions()
    {
        var tracker = new InMemoryPresenceTracker();
        var userId = Guid.NewGuid();

        Assert.True(tracker.AddConnection(userId, "conn-1"));
        Assert.True(tracker.IsOnline(userId));
        Assert.False(tracker.AddConnection(userId, "conn-2"));
        Assert.False(tracker.RemoveConnection(userId, "conn-1"));
        Assert.True(tracker.IsOnline(userId));
        Assert.True(tracker.RemoveConnection(userId, "conn-2"));
        Assert.False(tracker.IsOnline(userId));
    }

    [Fact]
    public void CollectionManifestFormatter_Should_Format_Json_And_Text_LoadOrder()
    {
        var manifest = new CollectionManifestDto(
            "Skyrim Essentials",
            "skyrim-se",
            "1.6.1170",
            2,
            [
                new CollectionManifestItemDto(2, "Modern UI", "1.4.0", "modern-ui.zip", "deadbeef", false, "Optional HUD"),
                new CollectionManifestItemDto(1, "Aurora Weather", "2.4.1", "aurora.zip", "cafebabe", true, "Install first")
            ]);

        var json = CollectionManifestFormatter.FormatJson(manifest);
        using var parsed = JsonDocument.Parse(json);
        Assert.Equal("Skyrim Essentials", parsed.RootElement.GetProperty("title").GetString());
        Assert.Equal("skyrim-se", parsed.RootElement.GetProperty("gameSlug").GetString());
        Assert.Equal("1.6.1170", parsed.RootElement.GetProperty("gameVersion").GetString());
        Assert.Equal(2, parsed.RootElement.GetProperty("revisionNumber").GetInt32());
        Assert.Equal(2, parsed.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal("aurora.zip", parsed.RootElement.GetProperty("items")[1].GetProperty("fileName").GetString());
        Assert.Equal("cafebabe", parsed.RootElement.GetProperty("items")[1].GetProperty("sha256Hex").GetString());

        var text = CollectionManifestFormatter.FormatText(manifest);
        var idx1 = text.IndexOf("[001] (REQUIRED) Aurora Weather v2.4.1", StringComparison.Ordinal);
        var idx2 = text.IndexOf("[002] (OPTIONAL) Modern UI v1.4.0", StringComparison.Ordinal);
        Assert.True(idx1 >= 0);
        Assert.True(idx2 > idx1);
        Assert.Contains("File: aurora.zip", text, StringComparison.Ordinal);
        Assert.Contains("SHA256: cafebabe", text, StringComparison.Ordinal);
        Assert.Contains("Notes: Install first", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndToEnd_All_Modules_And_Gap_Integrations_Should_Work()
    {
        using var client = _factory.CreateClient();

        // 1. Health JSON, Correlation-ID & 12 Games seeded
        var healthRes = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, healthRes.StatusCode);
        Assert.True(healthRes.Headers.Contains("X-Correlation-ID"));
        var healthJson = await healthRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Healthy", healthJson.GetProperty("status").GetString());
        Assert.True(healthJson.GetProperty("checks").GetArrayLength() >= 2);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        var gamesJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/games");
        Assert.True(gamesJson.GetProperty("totalCount").GetInt64() >= 22);

        // 1b. Dev-only demo accounts endpoint & real-world mods catalog across all 12 games
        var devAccounts = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/dev-demo-accounts");
        Assert.True(devAccounts.GetProperty("standardAccounts").GetArrayLength() >= 2);
        Assert.True(devAccounts.GetProperty("adminAccounts").GetArrayLength() >= 1);
        Assert.Equal(_adminEmail, devAccounts.GetProperty("adminAccounts")[0].GetProperty("email").GetString());

        var memberAcc = devAccounts.GetProperty("standardAccounts").EnumerateArray()
            .First(a => a.GetProperty("role").GetString() == "Member");
        var memberLoginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            emailOrUserName = memberAcc.GetProperty("email").GetString(),
            password = memberAcc.GetProperty("password").GetString()
        });
        Assert.Equal(HttpStatusCode.OK, memberLoginRes.StatusCode);

        var skseDetail = await client.GetFromJsonAsync<JsonElement>("/api/v1/games/skyrim-se/mods/skse64");
        var skseId = skseDetail.GetProperty("id").GetGuid();
        var skseFileId = skseDetail.GetProperty("files")[0].GetProperty("id").GetGuid();
        Assert.Equal(5, skseDetail.GetProperty("files").GetArrayLength());
        Assert.Equal(10, skseDetail.GetProperty("reviewCount").GetInt32());

        var sksePreview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/files/{skseFileId}/preview");
        Assert.Contains(sksePreview.GetProperty("entries").EnumerateArray(),
            e => e.GetProperty("path").GetString() == "meta/manifest.json");
        Assert.Contains(sksePreview.GetProperty("entries").EnumerateArray(),
            e => e.GetProperty("path").GetString() == "docs/INSTALL.md");
        Assert.Contains(sksePreview.GetProperty("entries").EnumerateArray(),
            e => e.GetProperty("path").GetString() == "Data/SKSE/skse.ini");

        var skyUiDetail = await client.GetFromJsonAsync<JsonElement>("/api/v1/games/skyrim-se/mods/skyui-se");
        Assert.Contains(skyUiDetail.GetProperty("dependencies").EnumerateArray(),
            d => d.GetProperty("requiredModId").ValueKind == JsonValueKind.String
                && d.GetProperty("requiredModId").GetGuid() == skseId);

        (string Game, string Mod)[] realSpotChecks =
        [
            ("cyberpunk-2077", "cyber-engine-tweaks"),
            ("baldurs-gate-3", "bg3-script-extender"),
            ("elden-ring", "elden-ring-seamless-coop"),
            ("witcher-3", "witcher-3-hd-reworked-project"),
            ("minecraft", "sodium"),
            ("gta-v", "script-hook-v"),
            ("stardew-valley", "smapi"),
            ("bannerlord", "bannerlord-harmony"),
            ("rdr2", "rampage-trainer-rdr2"),
            ("fallout-4", "f4se"),
            ("terraria", "calamity-mod"),
            ("world-of-warcraft", "dbm-core"),
            ("lethal-company", "morecompany"),
            ("valheim", "valheim-bepinexpack"),
            ("palworld", "palworld-ue4ss"),
            ("ets2", "promods-europe"),
            ("hogwarts-legacy", "blueprint-apparate-modloader"),
            ("starfield", "sfse"),
            ("monster-hunter-world", "strackers-loader"),
            ("subnautica", "subnautica-nautilus"),
            ("kingdom-come-deliverance", "kcd-unlimited-saving")
        ];
        foreach (var (gameSlug, modSlug) in realSpotChecks)
        {
            var realMod = await client.GetFromJsonAsync<JsonElement>($"/api/v1/games/{gameSlug}/mods/{modSlug}");
            Assert.True(realMod.GetProperty("files").GetArrayLength() >= 2, $"{gameSlug}/{modSlug} should have multiple versions.");
            Assert.True(realMod.GetProperty("reviewCount").GetInt32() >= 10, $"{gameSlug}/{modSlug} should have 10 seeded reviews.");
        }

        // 2. Search (excludes NSFW by default, includes when requested) + rich autocomplete
        var sfwSearch = await client.GetFromJsonAsync<JsonElement>("/api/v1/search/mods?q=tavern&includeAdult=false");
        Assert.Equal(0, sfwSearch.GetProperty("items").GetArrayLength());
        var nsfwSearch = await client.GetFromJsonAsync<JsonElement>("/api/v1/search/mods?q=tavern&includeAdult=true");
        Assert.Equal(1, nsfwSearch.GetProperty("items").GetArrayLength());
        Assert.NotEqual(Guid.Empty, nsfwSearch.GetProperty("items")[0].GetProperty("primaryAuthorId").GetGuid());

        var skyrimModsList = await client.GetFromJsonAsync<JsonElement>("/api/v1/games/skyrim-se/mods");
        Assert.True(skyrimModsList.GetProperty("items").GetArrayLength() >= 1);
        Assert.NotEqual(Guid.Empty, skyrimModsList.GetProperty("items")[0].GetProperty("primaryAuthorId").GetGuid());

        var autocomplete = await client.GetFromJsonAsync<JsonElement>("/api/v1/search/autocomplete?q=hyperion&limit=5");
        Assert.True(autocomplete.GetArrayLength() >= 1);
        Assert.True(autocomplete[0].GetProperty("isPaid").GetBoolean());
        Assert.Equal(499, autocomplete[0].GetProperty("priceCents").GetInt64());
        Assert.NotEqual(Guid.Empty, autocomplete[0].GetProperty("primaryAuthorId").GetGuid());

        // 3. Mod detail, 6 versions, 10+ comments & ratings
        var modDetail = await client.GetFromJsonAsync<JsonElement>("/api/v1/games/skyrim-se/mods/aurora-weather-redux");
        var modId = modDetail.GetProperty("id").GetGuid();
        var fileId = modDetail.GetProperty("files")[0].GetProperty("id").GetGuid();
        Assert.Equal(6, modDetail.GetProperty("files").GetArrayLength());
        Assert.True(modDetail.GetProperty("dependencies").GetArrayLength() >= 1);
        Assert.True(modDetail.GetProperty("conflicts").GetArrayLength() >= 1);
        Assert.True(modDetail.GetProperty("averageRating").GetDouble() > 0);
        Assert.True(modDetail.GetProperty("reviewCount").GetInt32() >= 10);

        // Archive tree preview on seeded .zip file
        var previewRes = await client.GetAsync($"/api/v1/files/{fileId}/preview");
        Assert.Equal(HttpStatusCode.OK, previewRes.StatusCode);
        var previewJson = await previewRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("zip", previewJson.GetProperty("format").GetString());
        Assert.False(previewJson.GetProperty("isTruncated").GetBoolean());
        Assert.Contains(previewJson.GetProperty("entries").EnumerateArray(),
            e => e.GetProperty("path").GetString() == "Data/AuroraWeatherRedux.esp" && !e.GetProperty("isDirectory").GetBoolean());
        Assert.Contains(previewJson.GetProperty("entries").EnumerateArray(),
            e => e.GetProperty("path").GetString() == "meta/manifest.json" && !e.GetProperty("isDirectory").GetBoolean());

        var seededComments = await client.GetFromJsonAsync<JsonElement>($"/api/v1/mods/{modId}/comments");
        Assert.True(seededComments.GetArrayLength() >= 10);

        var initialBreakdown = await client.GetFromJsonAsync<JsonElement>($"/api/v1/mods/{modId}/rating-breakdown");
        var initialStar5 = initialBreakdown.GetProperty("star5").GetInt32();
        var initialReviewCount = initialBreakdown.GetProperty("reviewCount").GetInt32();
        var starSum = initialStar5
            + initialBreakdown.GetProperty("star4").GetInt32()
            + initialBreakdown.GetProperty("star3").GetInt32()
            + initialBreakdown.GetProperty("star2").GetInt32()
            + initialBreakdown.GetProperty("star1").GetInt32();
        Assert.Equal(initialReviewCount, starSum);
        Assert.True(initialBreakdown.GetProperty("averageRating").GetDouble() > 0);

        // Random mod discovery & anonymous follow status
        var randomHit = await client.GetFromJsonAsync<JsonElement>("/api/v1/search/random?gameSlug=skyrim-se&includeAdult=false");
        Assert.Equal("skyrim-se", randomHit.GetProperty("gameSlug").GetString());
        Assert.False(randomHit.GetProperty("isAdultContent").GetBoolean());
        var missingRandom = await client.GetAsync("/api/v1/search/random?gameSlug=nonexistent-game-xyz");
        Assert.Equal(HttpStatusCode.NotFound, missingRandom.StatusCode);

        var anonFollowStatus = await client.GetFromJsonAsync<JsonElement>($"/api/v1/follows/mods/{modId}/status");
        Assert.False(anonFollowStatus.GetProperty("isFollowing").GetBoolean());
        var initialFollowerCount = anonFollowStatus.GetProperty("followerCount").GetInt32();

        // 4. Dual Auth: Admin rejected from /auth/login (403), succeeds on /admin/auth/login
        var adminOnUserPortal = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            emailOrUserName = _adminEmail,
            password = _adminPassword
        });
        Assert.Equal(HttpStatusCode.Forbidden, adminOnUserPortal.StatusCode);

        var adminLoginRes = await client.PostAsJsonAsync("/api/v1/admin/auth/login", new
        {
            emailOrUserName = _adminEmail,
            password = _adminPassword
        });
        Assert.Equal(HttpStatusCode.OK, adminLoginRes.StatusCode);
        var adminToken = (await adminLoginRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        // 5. Register regular user & authenticate
        var user1Email = $"it_{Guid.NewGuid():N}@example.com";
        var registerResponse = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            userName = $"ituser_{Guid.NewGuid():N}"[..16],
            email = user1Email,
            password = $"Test!{Guid.NewGuid():N}7a",
            displayName = "Integration User",
            preferredLanguage = "tr"
        });
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        var auth = await registerResponse.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = auth.GetProperty("accessToken").GetString()!;
        var user1Id = auth.GetProperty("user").GetProperty("id").GetGuid();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 6. Endorsement rejected before download
        var earlyEndorse = await client.PostAsync($"/api/v1/mods/{modId}/endorse", null);
        Assert.Equal(HttpStatusCode.BadRequest, earlyEndorse.StatusCode);

        // 7. Download link + signed archive stream + X-Content-SHA256 header
        var linkRes = await client.PostAsync($"/api/v1/files/{fileId}/download-link", null);
        Assert.Equal(HttpStatusCode.OK, linkRes.StatusCode);
        var linkJson = await linkRes.Content.ReadFromJsonAsync<JsonElement>();
        var downloadUrl = linkJson.GetProperty("downloadUrl").GetString()!;
        var expectedSha = linkJson.GetProperty("sha256Hex").GetString()!;
        var fileStreamRes = await client.GetAsync(downloadUrl);
        Assert.Equal(HttpStatusCode.OK, fileStreamRes.StatusCode);
        Assert.True(fileStreamRes.Headers.TryGetValues("X-Content-SHA256", out var shaValues));
        Assert.Equal(expectedSha, shaValues.Single());
        var zipBytes = await fileStreamRes.Content.ReadAsByteArrayAsync();
        Assert.True(zipBytes.Length > 20);

        // 8. Endorsement succeeds after download
        var validEndorse = await client.PostAsync($"/api/v1/mods/{modId}/endorse", null);
        Assert.Equal(HttpStatusCode.OK, validEndorse.StatusCode);
        Assert.True((await validEndorse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isEndorsed").GetBoolean());

        // 9. Paid Mod entitlement gate, promo checkout, idempotency, library & atomic refund
        var paidModDetail = await client.GetFromJsonAsync<JsonElement>("/api/v1/games/cyberpunk-2077/mods/hyperion-cyberware-pack");
        var paidModId = paidModDetail.GetProperty("id").GetGuid();
        var paidFileId = paidModDetail.GetProperty("files")[0].GetProperty("id").GetGuid();
        Assert.True(paidModDetail.GetProperty("isPaid").GetBoolean());

        var blockedPaidDownload = await client.PostAsync($"/api/v1/files/{paidFileId}/download-link", null);
        Assert.Equal(HttpStatusCode.Forbidden, blockedPaidDownload.StatusCode);

        var promoCheck = await client.GetFromJsonAsync<JsonElement>("/api/v1/checkout/validate-promo?code=MOD10&subtotalCents=499");
        Assert.True(promoCheck.GetProperty("isValid").GetBoolean());
        Assert.Equal(49, promoCheck.GetProperty("discountCents").GetInt64());

        var compatRes = await client.PostAsJsonAsync("/api/v1/checkout/check-compatibility", new
        {
            modIds = new[] { modId },
            gameVersion = "9.9.9"
        });
        Assert.Equal(HttpStatusCode.OK, compatRes.StatusCode);
        var compatJson = await compatRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(compatJson.GetProperty("isCompatible").GetBoolean());
        Assert.True(compatJson.GetProperty("versionMismatches").GetArrayLength() >= 1);

        var idempotencyKey = $"it-pay-{Guid.NewGuid():N}";
        using var payReq1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/checkout/pay")
        {
            Content = JsonContent.Create(new
            {
                items = new[] { new { itemType = 1, referenceId = paidModId } },
                cardNumber = "4242424242424242",
                cardHolder = "Integration Buyer",
                expiry = "12/29",
                cvv = "424",
                promoCode = "MOD10"
            })
        };
        payReq1.Headers.Add("Idempotency-Key", idempotencyKey);
        var payRes1 = await client.SendAsync(payReq1);
        Assert.Equal(HttpStatusCode.OK, payRes1.StatusCode);
        var order1 = await payRes1.Content.ReadFromJsonAsync<JsonElement>();
        var orderId = order1.GetProperty("id").GetGuid();
        var orderNumber = order1.GetProperty("orderNumber").GetString()!;
        Assert.Equal(450, order1.GetProperty("totalCents").GetInt64());

        // Order receipt export for buyer
        var receiptRes = await client.GetAsync($"/api/v1/orders/{orderId}/receipt");
        Assert.Equal(HttpStatusCode.OK, receiptRes.StatusCode);
        Assert.Contains("attachment", receiptRes.Content.Headers.ContentDisposition?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(orderNumber, receiptRes.Content.Headers.ContentDisposition?.ToString() ?? string.Empty, StringComparison.Ordinal);
        var receiptText = await receiptRes.Content.ReadAsStringAsync();
        Assert.Contains(orderNumber, receiptText, StringComparison.Ordinal);
        Assert.Contains("Hyperion Cyberware Expansion", receiptText, StringComparison.Ordinal);

        // Repeat with same idempotency key returns same order id
        using var payReq2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/checkout/pay")
        {
            Content = JsonContent.Create(new
            {
                items = new[] { new { itemType = 1, referenceId = paidModId } },
                cardNumber = "4242424242424242",
                cardHolder = "Integration Buyer",
                expiry = "12/29",
                cvv = "424",
                promoCode = "MOD10"
            })
        };
        payReq2.Headers.Add("Idempotency-Key", idempotencyKey);
        var payRes2 = await client.SendAsync(payReq2);
        Assert.Equal(HttpStatusCode.OK, payRes2.StatusCode);
        var order2 = await payRes2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(orderId, order2.GetProperty("id").GetGuid());

        // Paid download now allowed!
        var allowedPaidDownload = await client.PostAsync($"/api/v1/files/{paidFileId}/download-link", null);
        Assert.Equal(HttpStatusCode.OK, allowedPaidDownload.StatusCode);

        // Library contains mod
        var libraryJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/library");
        Assert.Contains(libraryJson.EnumerateArray(), item => item.GetProperty("modId").GetGuid() == paidModId && !item.GetProperty("isRevoked").GetBoolean());

        // Star rating comment updates averageRating & exposes IsVerifiedDownload
        var ratedCommentRes = await client.PostAsJsonAsync($"/api/v1/mods/{modId}/comments", new
        {
            parentCommentId = (Guid?)null,
            body = "Harika mod! 5 yıldız.",
            rating = 5
        });
        Assert.Equal(HttpStatusCode.Created, ratedCommentRes.StatusCode);
        var createdComment = await ratedCommentRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(createdComment.GetProperty("isVerifiedDownload").GetBoolean());

        var commentsAfterDownload = await client.GetFromJsonAsync<JsonElement>($"/api/v1/mods/{modId}/comments");
        Assert.Contains(commentsAfterDownload.EnumerateArray(),
            c => c.GetProperty("userId").GetGuid() == user1Id && c.GetProperty("isVerifiedDownload").GetBoolean());
        Assert.Contains(commentsAfterDownload.EnumerateArray(),
            c => c.GetProperty("userId").GetGuid() != user1Id && !c.GetProperty("isVerifiedDownload").GetBoolean());

        var updatedBreakdown = await client.GetFromJsonAsync<JsonElement>($"/api/v1/mods/{modId}/rating-breakdown");
        Assert.Equal(initialReviewCount + 1, updatedBreakdown.GetProperty("reviewCount").GetInt32());
        Assert.Equal(initialStar5 + 1, updatedBreakdown.GetProperty("star5").GetInt32());

        // Toggle follow -> check status & hydrated /follows/details
        var toggleFollowRes = await client.PostAsJsonAsync("/api/v1/follows/toggle", new { targetType = 1, targetId = modId });
        Assert.Equal(HttpStatusCode.OK, toggleFollowRes.StatusCode);
        Assert.True((await toggleFollowRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isFollowing").GetBoolean());

        var authFollowStatus = await client.GetFromJsonAsync<JsonElement>($"/api/v1/follows/mods/{modId}/status");
        Assert.True(authFollowStatus.GetProperty("isFollowing").GetBoolean());
        Assert.Equal(initialFollowerCount + 1, authFollowStatus.GetProperty("followerCount").GetInt32());

        var followDetails = await client.GetFromJsonAsync<JsonElement>("/api/v1/follows/details");
        Assert.Contains(followDetails.GetProperty("mods").EnumerateArray(),
            m => m.GetProperty("modId").GetGuid() == modId && m.GetProperty("gameSlug").GetString() == "skyrim-se");

        var updatedModDetail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/mods/{modId}");
        Assert.Equal(modDetail.GetProperty("reviewCount").GetInt32() + 1, updatedModDetail.GetProperty("reviewCount").GetInt32());

        // 10. Direct Message upload, send, search & read receipts
        var user2Res = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            userName = $"itpeer_{Guid.NewGuid():N}"[..16],
            email = $"it2_{Guid.NewGuid():N}@example.com",
            password = $"Test!{Guid.NewGuid():N}7a",
            displayName = "Peer User",
            preferredLanguage = "tr"
        });
        Assert.Equal(HttpStatusCode.Created, user2Res.StatusCode);
        var user2Auth = await user2Res.Content.ReadFromJsonAsync<JsonElement>();
        var user2Token = user2Auth.GetProperty("accessToken").GetString()!;
        var user2Id = user2Auth.GetProperty("user").GetProperty("id").GetGuid();

        using var uploadContent = new MultipartFormDataContent();
        var logBytes = System.Text.Encoding.UTF8.GetBytes("Load order log ok");
        var fileContent = new ByteArrayContent(logBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        uploadContent.Add(fileContent, "file", "loadorder.txt");
        var dmUploadRes = await client.PostAsync("/api/v1/messages/upload", uploadContent);
        Assert.Equal(HttpStatusCode.Created, dmUploadRes.StatusCode);
        var uploadedAtt = await dmUploadRes.Content.ReadFromJsonAsync<JsonElement>();
        var attachmentId = uploadedAtt.GetProperty("id").GetGuid();

        var dmSendRes = await client.PostAsJsonAsync("/api/v1/messages", new
        {
            recipientUserId = user2Id,
            body = "Merhaba ekteki load order dosyasina bakar misin?",
            attachmentId
        });
        Assert.Equal(HttpStatusCode.Created, dmSendRes.StatusCode);
        var dmSent = await dmSendRes.Content.ReadFromJsonAsync<JsonElement>();
        var conversationId = dmSent.GetProperty("conversationId").GetGuid();

        // Peer searches conversation, downloads attachment with nosniff, and marks read
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
        var otherUserReceiptRes = await client.GetAsync($"/api/v1/orders/{orderId}/receipt");
        Assert.Equal(HttpStatusCode.Forbidden, otherUserReceiptRes.StatusCode);

        var searchThread = await client.GetFromJsonAsync<JsonElement>($"/api/v1/messages/conversations/{conversationId}?q=load%20order");
        Assert.Equal(1, searchThread.GetArrayLength());

        var attGetRes = await client.GetAsync($"/api/v1/messages/attachments/{attachmentId}");
        Assert.Equal(HttpStatusCode.OK, attGetRes.StatusCode);
        Assert.Equal("nosniff", attGetRes.Headers.GetValues("X-Content-Type-Options").Single());

        var markReadRes = await client.PostAsync($"/api/v1/messages/conversations/{conversationId}/read", null);
        Assert.Equal(HttpStatusCode.OK, markReadRes.StatusCode);
        Assert.Equal(1, (await markReadRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("markedCount").GetInt32());

        // 11. Admin refund revokes paid mod license & blocks download again + audit log check
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var refundRes = await client.PostAsJsonAsync($"/api/v1/admin/monetization/orders/{orderId}/refund", new
        {
            reason = "Integration test refund"
        });
        Assert.Equal(HttpStatusCode.OK, refundRes.StatusCode);
        Assert.Equal(4, (await refundRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetInt32());

        // Switch back to buyer: download is blocked again!
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var revokedDownload = await client.PostAsync($"/api/v1/files/{paidFileId}/download-link", null);
        Assert.Equal(HttpStatusCode.Forbidden, revokedDownload.StatusCode);

        // API Key + nxm:// deep link + Manager API validation
        var keyRes = await client.PostAsJsonAsync("/api/v1/api-keys", new { name = "Vortex Test", scopes = new[] { "mods:read", "files:download" } });
        Assert.Equal(HttpStatusCode.Created, keyRes.StatusCode);
        var plainApiKey = (await keyRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("plainTextKey").GetString()!;

        using var validateReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/manager/v1/validate");
        validateReq.Headers.Add("X-Api-Key", plainApiKey);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(validateReq)).StatusCode);

        var nxmRes = await client.PostAsync($"/api/v1/manager/v1/files/{fileId}/nxm-link", null);
        Assert.Equal(HttpStatusCode.OK, nxmRes.StatusCode);
        Assert.StartsWith("nxm://skyrim-se/mods/", (await nxmRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nxmUri").GetString()!);

        // Bug tracker, Collections, Forum, Moderation guard, Plans/Quotas
        var bugRes = await client.PostAsJsonAsync($"/api/v1/mods/{modId}/bugs", new { title = "Test Bug", description = "Steps", gameVersion = "1.6.1170", modVersion = "2.4.1" });
        Assert.Equal(HttpStatusCode.Created, bugRes.StatusCode);
        var collectionsJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/collections");
        Assert.True(collectionsJson.GetProperty("totalCount").GetInt64() >= 1);

        var manifestTxtRes = await client.GetAsync("/api/v1/collections/skyrim-essentials-2026/manifest?format=txt");
        Assert.Equal(HttpStatusCode.OK, manifestTxtRes.StatusCode);
        Assert.Contains("skyrim-essentials-2026-load-order.txt", manifestTxtRes.Content.Headers.ContentDisposition?.ToString() ?? string.Empty, StringComparison.Ordinal);
        var manifestTxt = await manifestTxtRes.Content.ReadAsStringAsync();
        Assert.Contains("REQUIRED", manifestTxt, StringComparison.Ordinal);
        Assert.Contains("[001]", manifestTxt, StringComparison.Ordinal);

        var manifestJsonRes = await client.GetAsync("/api/v1/collections/skyrim-essentials-2026/manifest?format=json");
        Assert.Equal(HttpStatusCode.OK, manifestJsonRes.StatusCode);
        Assert.Contains("skyrim-essentials-2026-manifest.json", manifestJsonRes.Content.Headers.ContentDisposition?.ToString() ?? string.Empty, StringComparison.Ordinal);
        var manifestJson = await manifestJsonRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("skyrim-se", manifestJson.GetProperty("gameSlug").GetString());
        Assert.True(manifestJson.GetProperty("items").GetArrayLength() >= 1);
        var reportRes = await client.PostAsJsonAsync("/api/v1/reports", new { targetType = 1, targetId = modId, reason = "Test report", details = "Smoke test" });
        Assert.Equal(HttpStatusCode.Created, reportRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/moderation/reports")).StatusCode);
        Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/v1/plans")).GetArrayLength() >= 2);
        Assert.Equal("free", (await client.GetFromJsonAsync<JsonElement>("/api/v1/quotas/me")).GetProperty("planCode").GetString());
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/v1/donations/wallet")).GetProperty("balancePoints").GetInt64());

        // Verify outbox processed AdminLoginAuditIntegrationEvent into AuditLogs
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await Task.Delay(2500);
        var auditLogsJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/moderation/audit-logs?page=1&pageSize=20");
        Assert.Contains(auditLogsJson.GetProperty("items").EnumerateArray(),
            entry => entry.GetProperty("action").GetString() == "auth.admin_login.success");

        // Verify portable SQLite Activity & Audit endpoints (/api/v1/audit/*)
        var platformAuditJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/audit/logs?page=1&pageSize=50");
        var auditActions = platformAuditJson.GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("action").GetString())
            .ToList();
        Assert.Contains("auth.login.success", auditActions);
        Assert.Contains("auth.admin_login.success", auditActions);
        Assert.Contains("order.completed", auditActions);
        Assert.Contains("order.refunded", auditActions);

        var summaryJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/audit/summary");
        Assert.True(summaryJson.GetProperty("totalEvents").GetInt64() >= 4);
        Assert.True(summaryJson.GetProperty("authSuccessCount").GetInt64() >= 2);
        Assert.True(summaryJson.GetProperty("purchaseCount").GetInt64() >= 2);

        var csvRes = await client.GetAsync("/api/v1/audit/export/csv");
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        Assert.Contains("text/csv", csvRes.Content.Headers.ContentType?.ToString() ?? string.Empty, StringComparison.Ordinal);

        // User-scoped my-activity isolation + OpenAPI endpoint check
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/audit/logs")).StatusCode);
        var myActivity = await client.GetFromJsonAsync<JsonElement>("/api/v1/audit/my-activity?page=1&pageSize=20");
        Assert.True(myActivity.GetProperty("totalCount").GetInt64() >= 1);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/openapi/v1.json")).StatusCode);

        _ = user1Id;
    }
}
