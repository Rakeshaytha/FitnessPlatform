using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberPrivacyEndpoints
{
    private const string AnalyticsKey = "member-product-milestones";
    private const string PreferenceKey = "member-privacy-preferences";
    private const string ConsentLedgerKey = "member-consent-ledger";

    internal static void MapMemberPrivacy(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/member/privacy").RequireAuthorization(policy => policy.RequireRole("Member"));
        group.MapGet("/export", ExportAsync);
        group.MapGet("/consents", async (HttpContext http, IAppPreferenceStore store, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            var events = await store.ReadAsync<List<ConsentEventRecord>>(ConsentLedgerKey, userId, ct) ?? [];
            return Results.Ok(events.OrderByDescending(e => e.RecordedAtUtc).ToArray());
        });
        group.MapPost("/consents", async (RecordConsentEventRequest request, HttpContext http,
            IAppPreferenceStore store, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();

            var purpose = request.Purpose?.Trim();
            var version = request.NoticeVersion?.Trim();
            var locale = request.Locale?.Trim();
            if (string.IsNullOrWhiteSpace(purpose) || !ConsentPurposes.All.Contains(purpose) ||
                string.IsNullOrWhiteSpace(version) || version.Length > 50 ||
                string.IsNullOrWhiteSpace(locale) || locale.Length is < 2 or > 15)
            {
                return Results.BadRequest(new { Error = "Provide a valid consent purpose, notice version, and locale." });
            }

            var now = clock.GetUtcNow();
            var entry = new ConsentEventRecord(Guid.NewGuid(), purpose, version, locale, request.Granted, now);
            var ledger = await store.ReadAsync<List<ConsentEventRecord>>(ConsentLedgerKey, userId, ct) ?? [];
            ledger.Add(entry);
            await store.SaveAsync(ConsentLedgerKey, userId, ledger, ct);

            if (purpose == ConsentPurposes.ProductAnalytics)
                await store.SaveAsync(PreferenceKey, userId, new MemberPrivacyPreferences(request.Granted, now), ct);

            return Results.Ok(entry);
        }).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapPost("/product-milestones", async (RecordProductMilestone input, HttpContext http,
            IAppPreferenceStore store, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            if (input.Platform is not ("android" or "ios") ||
                input.Event is not ("plan-started" or "first-workout-logged" or "first-workout-completed"))
                return Results.BadRequest();

            var consent = await store.ReadAsync<MemberPrivacyPreferences>(PreferenceKey, userId, ct);
            if (consent?.ProductAnalyticsAllowed != true) return Results.NoContent();

            var milestones = await store.ReadAsync<List<ProductMilestone>>(AnalyticsKey, userId, ct) ?? [];
            if (milestones.All(item => item.Event != input.Event))
            {
                milestones.Add(new(input.Event, input.Platform, clock.GetUtcNow()));
                await store.SaveAsync(AnalyticsKey, userId, milestones, ct);
            }

            return Results.NoContent();
        }).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapGet("/preferences", async (HttpContext http, IAppPreferenceStore store, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            return Results.Ok(await store.ReadAsync<MemberPrivacyPreferences>(PreferenceKey, userId, ct) ?? new());
        });
        group.MapPut("/preferences", async (UpdateMemberPrivacyPreferences request, HttpContext http,
            IAppPreferenceStore store, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
            if (request.ProductAnalyticsAllowed is not bool allowed)
                return Results.BadRequest(new { Error = "Choose whether to allow optional product analytics." });
            var current = await store.ReadAsync<MemberPrivacyPreferences>(PreferenceKey, userId, ct);
            if (current?.ProductAnalyticsAllowed == allowed) return Results.Ok(current);
            var now = clock.GetUtcNow();
            var updated = new MemberPrivacyPreferences(allowed, now);
            await store.SaveAsync(PreferenceKey, userId, updated, ct);
            var ledger = await store.ReadAsync<List<ConsentEventRecord>>(ConsentLedgerKey, userId, ct) ?? [];
            ledger.Add(new ConsentEventRecord(Guid.NewGuid(), ConsentPurposes.ProductAnalytics, "current", "en", allowed, now));
            await store.SaveAsync(ConsentLedgerKey, userId, ledger, ct);
            return Results.Ok(updated);
        }).AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static async Task<IResult> ExportAsync(HttpContext http, FitnessPlatformDbContext db, TimeProvider clock, IAppPreferenceStore store,
        CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId))
            return Results.Unauthorized();

        var account = await db.Users.AsNoTracking().Where(user => user.Id == userId && user.IsActive)
            .Select(user => new { user.Email, user.EmailConfirmed, user.CreatedAtUtc }).SingleOrDefaultAsync(ct);
        if (account is null)
            return Results.Unauthorized();

        var profile = await db.UserProfiles.AsNoTracking().Where(item => item.UserId == userId)
            .Select(item => new
            {
                item.Id, item.FirstName, item.LastName, item.DateOfBirth, item.CountryCode, item.HeightCm, item.WeightKg,
                item.ImageUrl, item.PlanningAllergies, item.PlanningInjuries, item.PreferredGymName, item.PreferredGymEquipment,
                item.CreatedAtUtc, item.UpdatedAtUtc
            }).SingleOrDefaultAsync(ct);
        var profileId = profile?.Id;
        var workoutPreferences = await db.WorkoutPreferences.AsNoTracking().Where(row => row.UserProfileId == profileId)
            .Select(row => new { row.TrainingLocation, row.ExperienceLevel, row.DaysPerWeek, row.SessionDurationMinutes })
            .SingleOrDefaultAsync(ct);
        var dietaryPreferences = await db.DietaryPreferences.AsNoTracking().Where(row => row.UserProfileId == profileId)
            .Select(row => new { row.DietType, row.PreferredCuisine, row.IncludesEggs, row.IncludesMeat })
            .SingleOrDefaultAsync(ct);
        var workouts = await db.WorkoutSessions.AsNoTracking().AsSplitQuery()
            .Where(session => session.UserProfileId == profileId)
            .OrderBy(session => session.WorkoutDate).ThenBy(session => session.Id)
            .Select(session => new
            {
                session.Id, session.WorkoutPlanName, session.WorkoutPlanVersionNumber, session.WorkoutDayName, session.WorkoutDate,
                session.TimeZoneId, session.Status, session.StartedAtUtc, session.CompletedAtUtc, session.CancelledAtUtc,
                session.TotalDurationSeconds, session.TotalPausedSeconds, session.Notes, session.HealthSource,
                session.HealthDistanceMeters,
                Exercises = session.Exercises.OrderBy(exercise => exercise.ExerciseOrder).Select(exercise => new
                {
                    exercise.ExerciseName, exercise.ExerciseOrder, exercise.Status, exercise.Notes, exercise.SkipReason,
                    Sets = exercise.Sets.OrderBy(set => set.SetNumber).Select(set => new
                    {
                        set.SetNumber, set.SetType, set.Status, set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds,
                        set.ActualDistanceMeters, set.ActualRestSeconds, set.Rpe, set.Notes, set.CompletedAtUtc, set.SkippedAtUtc
                    }).ToList()
                }).ToList()
            }).ToListAsync(ct);

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ContentDisposition = "attachment; filename=reppath-member-data.json";
        return Results.Ok(new
        {
            SchemaVersion = 1,
            ExportedAtUtc = clock.GetUtcNow(),
            Account = account,
            PrivacyPreferences = await store.ReadAsync<MemberPrivacyPreferences>(PreferenceKey, userId, ct) ?? new(),
            ConsentHistory = await store.ReadAsync<List<ConsentEventRecord>>(ConsentLedgerKey, userId, ct) ?? [],
            ProductMilestones = await store.ReadAsync<List<ProductMilestone>>(AnalyticsKey, userId, ct) ?? [],
            SupportRequests = await MemberSupportEndpoints.ReadMemberAsync(db, userId, ct),
            Profile = profile,
            WorkoutPreferences = workoutPreferences,
            DietaryPreferences = dietaryPreferences,
            Workouts = workouts
        });
    }
}
