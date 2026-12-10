using System.Security.Claims;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Filters;

internal sealed class MarketPlanningFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var configuration = http.RequestServices.GetRequiredService<IConfiguration>();
        var uaeEnabled = configuration.GetValue("Markets:AE:PlanningEnabled", true);
        var indiaEnabled = configuration.GetValue("Markets:IN:PlanningEnabled", true);
        if (uaeEnabled && indiaEnabled)
            return await next(context);

        if (Guid.TryParse(http.User.FindFirstValue("sub"), out var userId))
        {
            var db = http.RequestServices.GetRequiredService<FitnessPlatformDbContext>();
            var market = await db.UserProfiles.AsNoTracking().Where(profile => profile.UserId == userId)
                .Select(profile => profile.CountryCode).SingleOrDefaultAsync(http.RequestAborted);
            if ((market == "AE" && !uaeEnabled) || (market == "IN" && !indiaEnabled))
                return Results.Json(new
                {
                    Error = "Personalized planning is temporarily unavailable in your market.",
                    Code = "MARKET_PLANNING_DISABLED"
                }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return await next(context);
    }
}
