using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberPlanningIntakeEndpoints
{
    internal const string SafetyScreeningPreferenceKey = "member-safety-screening";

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

        var safety = app.MapGroup("/api/member/safety-screening")
            .RequireAuthorization(policy => policy.RequireRole("Member"));

        safety.MapGet("/", async (HttpContext http, IAppPreferenceStore preferences, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            var saved = await preferences.ReadAsync<SafetyScreeningStatusResponse>(SafetyScreeningPreferenceKey, userId, ct);
            return Results.Ok(saved ?? new SafetyScreeningStatusResponse(
                SafetyScreeningAnswers.CurrentQuestionnaireVersion,
                SafetyPathwayStatuses.Unscreened,
                SafetyPathwayStatuses.Unscreened,
                [],
                [],
                null));
        });

        safety.MapPut("/", async (SubmitSafetyScreeningRequest request, HttpContext http,
            FitnessPlatformDbContext db, IAppPreferenceStore preferences, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();

            var error = SafetyScreeningEvaluator.Validate(request);
            if (error is not null) return Results.BadRequest(new { Error = error });

            var profile = await db.UserProfiles.SingleOrDefaultAsync(item => item.UserId == userId, ct);
            if (profile is null) return Results.NotFound(new { Error = "Create your member profile first." });

            var status = SafetyScreeningEvaluator.Evaluate(request, clock.GetUtcNow());
            profile.PlanningInjuries = SafetyScreeningEvaluator.ToPlanningInjuriesCode(status);
            if (status.NutritionPathwayStatus == SafetyPathwayStatuses.Hold &&
                (string.IsNullOrWhiteSpace(profile.PlanningAllergies) ||
                 string.Equals(profile.PlanningAllergies.Trim(), "None", StringComparison.OrdinalIgnoreCase)))
            {
                profile.PlanningAllergies = "SAFETY_HOLD:NUTRITION";
            }
            else if (status.NutritionPathwayStatus == SafetyPathwayStatuses.Eligible &&
                     string.Equals(profile.PlanningAllergies, "SAFETY_HOLD:NUTRITION", StringComparison.Ordinal))
            {
                profile.PlanningAllergies = "None";
            }

            await db.SaveChangesAsync(ct);
            await preferences.SaveAsync(SafetyScreeningPreferenceKey, userId, status, ct);
            return Results.Ok(status);
        }).AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
