using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Infrastructure.Persistence;

namespace FitnessPlatform.Api.Endpoints;

internal static class MarketPublishingEndpoints
{
    internal static void MapMarketPublishing(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/content-publishing")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));
        admin.MapGet("/{market}", async (string market, MarketPublishingStore store, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return MarketPublishingStore.IsManaged(market) ? Results.Ok(await store.ReadAsync(market, ct)) : Results.NotFound();
        });
        admin.MapGet("/{market}/history", async (string market, MarketPublishingStore store, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return MarketPublishingStore.IsManaged(market) ? Results.Ok(await store.ReadAuditAsync(market, ct)) : Results.NotFound();
        });
        admin.MapPut("/{market}", async (string market, UpdateMarketPublishing input, MarketPublishingStore store,
            HttpContext http, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!MarketPublishingStore.IsManaged(market)) return Results.NotFound();
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var officerId)) return Results.Unauthorized();
            if (input.Exercises is not bool exercises || input.WorkoutTemplates is not bool templates || input.Nutrition is not bool nutrition)
                return Results.BadRequest(new { Error = "Set all three catalog publishing options." });
            return Results.Ok(await store.UpdateAsync(market, exercises, templates, nutrition, officerId, clock.GetUtcNow(), ct));
        }).AddEndpointFilter<SerializableTransactionFilter>();
    }
}
