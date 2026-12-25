using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ModForge.Modules.Monetization.Application;
using ModForge.Modules.Monetization.Domain;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Monetization.Endpoints;

public static class MonetizationCommerceEndpoints
{
    public static void MapCommerceEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var checkout = api.MapGroup("/checkout").WithTags("Commerce - Checkout");

        checkout.MapGet("/validate-promo", async (string? code, long? subtotalCents, ICommerceService service, CancellationToken ct) =>
        {
            var result = await service.ValidatePromoAsync(code ?? string.Empty, subtotalCents ?? 0, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        checkout.MapPost("/check-compatibility", async (CheckCompatibilityRequest request, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            var result = await service.CheckCompatibilityAsync(user.UserId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        checkout.MapPost("/pay", async (CheckoutPayRequest request, HttpContext httpContext, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var headerKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await service.CheckoutPayAsync(user.UserId.Value, request, headerKey, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        api.MapGet("/orders/mine", async (int? page, int? pageSize, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListMyOrdersAsync(user.UserId.Value, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Commerce - Orders").RequireAuthorization();

        api.MapGet("/orders/{orderId:guid}/receipt", async (Guid orderId, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.BuildReceiptAsync(orderId, user.UserId.Value, user.IsInRole(ModRoles.Admin), ct);
            return result.IsSuccess
                ? Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
                : mapResult(result);
        }).WithTags("Commerce - Orders").RequireAuthorization();

        api.MapGet("/library", async (ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListMyLibraryAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Commerce - Library").RequireAuthorization();

        var modPacks = api.MapGroup("/modpacks").WithTags("Commerce - ModPacks");

        modPacks.MapGet("/", async (string? gameSlug, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            var includeUnpublished = user.IsInRole(ModRoles.Admin);
            var result = await service.ListModPacksAsync(gameSlug, includeUnpublished, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        modPacks.MapGet("/{id:guid}", async (Guid id, ICommerceService service, CancellationToken ct) =>
        {
            var result = await service.GetModPackAsync(id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        modPacks.MapPost("/", async (SaveModPackRequest request, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.CreateModPackAsync(user.UserId.Value, user.IsInRole(ModRoles.Admin), request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/modpacks/{result.Value.Id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        modPacks.MapPut("/{id:guid}", async (Guid id, SaveModPackRequest request, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.UpdateModPackAsync(id, user.UserId.Value, user.IsInRole(ModRoles.Admin), request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        modPacks.MapDelete("/{id:guid}", async (Guid id, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.DeleteModPackAsync(id, user.UserId.Value, user.IsInRole(ModRoles.Admin), ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        }).RequireAuthorization();

        var wallet = api.MapGroup("/wallet").WithTags("Commerce - Creator Wallet").RequireAuthorization();

        wallet.MapGet("/summary", async (ICurrentUser user, ICreatorWalletService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetWalletSummaryAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        wallet.MapPost("/payout", async (RequestPayoutRequest request, ICurrentUser user, ICreatorWalletService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.RequestPayoutAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created("/api/v1/wallet/summary", result.Value) : mapResult(result);
        });

        wallet.MapGet("/analytics", async (int? days, ICurrentUser user, ICreatorWalletService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetAnalyticsAsync(user.UserId.Value, days ?? 30, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        var admin = api.MapGroup("/admin/monetization").WithTags("Admin - Monetization").RequireAuthorization(PolicyNames.RequireAdmin);

        admin.MapGet("/orders", async (OrderStatus? status, int? page, int? pageSize, ICommerceService service, CancellationToken ct) =>
        {
            var result = await service.AdminListOrdersAsync(status, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        admin.MapPost("/orders/{orderId:guid}/refund", async (Guid orderId, RefundOrderRequest request, ICurrentUser user, ICommerceService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AdminRefundOrderAsync(user.UserId.Value, orderId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        admin.MapGet("/payouts", async (PayoutStatus? status, int? page, int? pageSize, ICreatorWalletService service, CancellationToken ct) =>
        {
            var result = await service.AdminListPayoutsAsync(status, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        admin.MapPost("/payouts/{txId:guid}/resolve", async (Guid txId, ResolvePayoutRequest request, ICurrentUser user, ICreatorWalletService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AdminResolvePayoutAsync(user.UserId.Value, txId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        admin.MapGet("/promos", async (ICreatorWalletService service, CancellationToken ct) =>
        {
            var result = await service.AdminListPromosAsync(ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        admin.MapPost("/promos", async (SavePromoCodeRequest request, ICreatorWalletService service, CancellationToken ct) =>
        {
            var result = await service.AdminCreatePromoAsync(request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/admin/monetization/promos/{result.Value.Id}", result.Value) : mapResult(result);
        });

        admin.MapPut("/promos/{id:guid}", async (Guid id, SavePromoCodeRequest request, ICreatorWalletService service, CancellationToken ct) =>
        {
            var result = await service.AdminUpdatePromoAsync(id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        admin.MapDelete("/promos/{id:guid}", async (Guid id, ICreatorWalletService service, CancellationToken ct) =>
        {
            var result = await service.AdminDeletePromoAsync(id, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });
    }
}
