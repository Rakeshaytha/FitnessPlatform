using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberPlanningIntakeEndpoints
{
    public static void MapMemberPlanningIntake(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/member/planning-intake")
            .RequireAuthorization(policy => policy.RequireRole("Member"));

        group.MapGet("/", async (HttpContext http, FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            var intake = await db.UserProfiles.AsNoTracking().Where(profile => profile.UserId == userId)
                .Select(profile => new MemberPlanningIntake(profile.PlanningAllergies, profile.PlanningInjuries,
                    profile.PreferredGymName)).SingleOrDefaultAsync(ct);
            return intake is null ? Results.NotFound(new { Error = "Create your member profile first." }) : Results.Ok(intake);
        });

        group.MapPut("/", async (MemberPlanningIntake input, bool? preserveGym, HttpContext http,
            FitnessPlatformDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            if (input.Allergies?.Trim().Length > 1000 || input.Injuries?.Trim().Length > 1000 ||
                input.GymName?.Trim().Length > 150)
            {
                return Results.BadRequest(new { Error = "Allergy and injury notes are limited to 1,000 characters each. Gym names are limited to 150 characters." });
            }

            var profile = await db.UserProfiles.SingleOrDefaultAsync(item => item.UserId == userId, ct);
            if (profile is null) return Results.NotFound(new { Error = "Create your member profile first." });

            profile.PlanningAllergies = Normalize(input.Allergies);
            profile.PlanningInjuries = Normalize(input.Injuries);
            if (preserveGym != true)
            {
                var gym = Normalize(input.GymName);
                if (!string.Equals(profile.PreferredGymName, gym, StringComparison.OrdinalIgnoreCase))
                    profile.PreferredGymEquipment = null;
                profile.PreferredGymName = gym;
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new MemberPlanningIntake(profile.PlanningAllergies, profile.PlanningInjuries,
                profile.PreferredGymName));
        }).AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
