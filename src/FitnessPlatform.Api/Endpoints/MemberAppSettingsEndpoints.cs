using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberAppSettingsEndpoints
{
    internal const string PreferenceKey = "member-app-settings";
    internal const string ReminderScheduleKey = "member-reminder-schedule";

    public static void MapMemberAppSettings(this WebApplication app)
    {
        var members = app.MapGroup("/api/member").RequireAuthorization(policy => policy.RequireRole("Member"));
        var admin = app.MapGroup("/api/admin").RequireAuthorization(policy => policy.RequireRole("Admin"));

        members.MapGet("/settings", async (HttpContext http, IAppPreferenceStore store, CancellationToken ct) =>
            UserId(http) is Guid user ? Results.Ok(await store.ReadAsync<MemberAppSettings>(PreferenceKey, user, ct) ?? new()) : Results.Unauthorized()).WithName("GetMemberAppSettings").Produces<MemberAppSettings>();
        members.MapPut("/settings", async (MemberAppSettings request, HttpContext http, IAppPreferenceStore store, CancellationToken ct) =>
        {
            if (UserId(http) is not Guid user) return Results.Unauthorized();
            if (request.DefaultRestSeconds is < 5 or > 900) return Results.BadRequest(new { Error = "Choose a rest time between 5 and 900 seconds." });
            if (request.TimerLevels is { } levels && (levels & ~WorkoutTimerLevels.All) != 0)
                return Results.BadRequest(new { Error = "Choose valid workout timer levels." });
            if (request.TimerLevels is null)
            {
                var saved = await store.ReadAsync<MemberAppSettings>(PreferenceKey, user, ct);
                request = request with
                {
                    TimerLevels = request.TimerLevels ?? saved?.TimerLevels
                };
            }
            await store.SaveAsync(PreferenceKey, user, request, ct);
            return Results.NoContent();
        }).AddEndpointFilter<SerializableTransactionFilter>();

        members.MapGet("/reminders/schedule", async (HttpContext http, IAppPreferenceStore store, CancellationToken ct) =>
            UserId(http) is Guid user
                ? Results.Ok(await store.ReadAsync<WorkoutReminderSchedule>(ReminderScheduleKey, user, ct) ?? new WorkoutReminderSchedule())
                : Results.Unauthorized()).WithName("GetMemberReminderSchedule").Produces<WorkoutReminderSchedule>();

        members.MapPut("/reminders/schedule", async (WorkoutReminderSchedule request, HttpContext http, IAppPreferenceStore store, CancellationToken ct) =>
        {
            if (UserId(http) is not Guid user) return Results.Unauthorized();
            var error = WorkoutReminderScheduleEvaluator.Validate(request);
            if (error is not null) return Results.BadRequest(new { Error = error });
            var normalized = request with
            {
                TimeZoneId = request.TimeZoneId.Trim(),
                Weekdays = request.Weekdays?.Distinct().OrderBy(d => d).ToArray() ?? []
            };
            await store.SaveAsync(ReminderScheduleKey, user, normalized, ct);
            return Results.Ok(normalized);
        }).AddEndpointFilter<SerializableTransactionFilter>();

        members.MapGet("/reminders/in-app-check", async (HttpContext http, IAppPreferenceStore store,
            FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (UserId(http) is not Guid user) return Results.Unauthorized();
            var schedule = await store.ReadAsync<WorkoutReminderSchedule>(ReminderScheduleKey, user, ct) ?? new WorkoutReminderSchedule();
            var now = clock.GetUtcNow();
            var localDate = WorkoutReminderScheduleEvaluator.GetLocalDate(now, schedule.TimeZoneId);
            var completedToday = await db.WorkoutSessions.AsNoTracking()
                .AnyAsync(s => s.UserProfile.UserId == user &&
                    s.Status == WorkoutSessionStatuses.Completed &&
                    s.WorkoutDate == localDate, ct);
            return Results.Ok(WorkoutReminderScheduleEvaluator.EvaluateInApp(schedule, now, completedToday));
        }).WithName("EvaluateMemberInAppReminder").Produces<WorkoutReminderEvaluationResponse>();

        admin.MapGet("/workout-scheduling", async (WorkoutSchedulingService service, CancellationToken ct) =>
            Results.Ok(await service.PolicyAsync(ct))).WithName("GetWorkoutSchedulingPolicy").Produces<SchedulingPolicy>();
        admin.MapPut("/workout-scheduling", async (SchedulingPolicy policy, WorkoutSchedulingService service, CancellationToken ct) =>
        {
            if (policy.Enabled && !policy.AllowSuggested && !policy.AllowManual)
                return Results.BadRequest(new { Error = "Enable at least one scheduling mode." });
            await service.SavePolicyAsync(policy, ct);
            return Results.NoContent();
        }).AddEndpointFilter<SerializableTransactionFilter>();

        members.MapGet("/workout-plans/training/{id:guid}/schedule", async (Guid id, HttpContext http, WorkoutSchedulingService service, CancellationToken ct) =>
        {
            if (UserId(http) is not Guid user) return Results.Unauthorized();
            return await service.ReadAsync(user, id, ct) is { } value ? Results.Ok(value) : Results.NotFound();
        }).WithName("GetMemberWorkoutSchedule").Produces<WorkoutScheduleView>();
        members.MapPut("/workout-plans/training/{id:guid}/schedule", async (Guid id, WorkoutScheduleSetup request, HttpContext http,
            WorkoutSchedulingService service, CancellationToken ct) =>
            UserId(http) is Guid user ? WriteResult(await service.SetupAsync(user, id, request, ct)) : Results.Unauthorized())
            .AddEndpointFilter<SerializableTransactionFilter>();
        members.MapPost("/workout-plans/training/{id:guid}/schedule/move", async (Guid id, MoveWorkoutDay request, HttpContext http,
            WorkoutSchedulingService service, CancellationToken ct) =>
            UserId(http) is Guid user ? WriteResult(await service.MoveAsync(user, id, request, ct)) : Results.Unauthorized())
            .AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static IResult WriteResult(string? error) => error switch
    {
        null => Results.NoContent(),
        "Workout plan not found." => Results.NotFound(new { Error = error }),
        _ => Results.BadRequest(new { Error = error })
    };

    private static Guid? UserId(HttpContext http) => Guid.TryParse(http.User.FindFirstValue("sub"), out var user) ? user : null;
}
