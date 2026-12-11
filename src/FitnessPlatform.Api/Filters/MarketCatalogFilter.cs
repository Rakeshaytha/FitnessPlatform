using System.Security.Claims;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Filters;

internal abstract class MarketCatalogFilter : IEndpointFilter
{
    protected abstract bool IsPublished(FitnessPlatform.Contracts.Administration.MarketPublishingState state);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!http.User.IsInRole("Member") || !Guid.TryParse(http.User.FindFirstValue("sub"), out var userId))
            return await next(context);

        var db = http.RequestServices.GetRequiredService<FitnessPlatformDbContext>();
        var market = await db.UserProfiles.AsNoTracking().Where(profile => profile.UserId == userId)
            .Select(profile => profile.CountryCode).SingleOrDefaultAsync(http.RequestAborted);
        if (!MarketPublishingStore.IsManaged(market)) return await next(context);

        http.Response.Headers.CacheControl = "no-store";
        var state = await http.RequestServices.GetRequiredService<MarketPublishingStore>().ReadAsync(market!, http.RequestAborted);
        return IsPublished(state) ? await next(context) : Results.Json(new
        {
            Error = "This catalog is temporarily unavailable in your market.",
            Code = "MARKET_CONTENT_UNPUBLISHED"
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}

internal sealed class ExerciseMarketCatalogFilter : MarketCatalogFilter
{
    protected override bool IsPublished(FitnessPlatform.Contracts.Administration.MarketPublishingState state) => state.Exercises;
}

internal sealed class NutritionMarketCatalogFilter : MarketCatalogFilter
{
    protected override bool IsPublished(FitnessPlatform.Contracts.Administration.MarketPublishingState state) => state.Nutrition;
}
