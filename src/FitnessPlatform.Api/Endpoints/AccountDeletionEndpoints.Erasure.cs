using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static partial class AccountDeletionEndpoints
{
    private static async Task<IResult> EraseApplicationDataAsync(Guid reference, AccountDeletionConfirmation confirmation,
        HttpContext http, FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!TryUser(http, out var officerId)) return Results.Unauthorized();
        if (confirmation.Reference != reference || confirmation.Confirmation != "ERASE")
            return Results.BadRequest(new { Error = "Type ERASE to confirm removal from RepPath." });

        var request = await db.Set<AccountDeletionRequest>()
            .SingleOrDefaultAsync(item => item.Reference == reference && item.ConfirmedAtUtc != null, ct);
        if (request is null) return Results.NotFound();
        if (request.ApplicationErasedAtUtc is not null) return Results.Ok(Status(request));
        if (!await db.Users.AnyAsync(user => user.Id == request.UserId && !user.IsActive, ct))
            return Results.Conflict(new { Error = "The confirmed account is not disabled." });

        var userId = request.UserId;
        var profiles = db.UserProfiles.Where(profile => profile.UserId == userId);
        var profileIds = profiles.Select(profile => profile.Id);
        var plans = db.WorkoutPlans.Where(plan => plan.OwnerProfileId.HasValue && profileIds.Contains(plan.OwnerProfileId.Value));
        var planIds = plans.Select(plan => plan.Id);
        var exercises = db.Exercises.Where(exercise => exercise.OwnerUserId == userId);
        var exerciseIds = exercises.Select(exercise => exercise.Id);
        var assignments = db.MemberWorkoutPlanAssignments.Where(assignment => profileIds.Contains(assignment.UserProfileId));
        var assignmentIds = assignments.Select(assignment => assignment.Id);
        var sessions = db.WorkoutSessions.Where(session => profileIds.Contains(session.UserProfileId));
        var sessionIds = sessions.Select(session => session.Id);
        var sessionExercises = db.WorkoutSessionExercises.Where(exercise => sessionIds.Contains(exercise.WorkoutSessionId));

        if (await db.MemberWorkoutPlanAssignments.AnyAsync(item =>
                planIds.Contains(item.WorkoutPlanId) && !profileIds.Contains(item.UserProfileId), ct) ||
            await db.WorkoutPlanExercises.AnyAsync(item => exerciseIds.Contains(item.ExerciseId) &&
                !planIds.Contains(item.WorkoutPlanDay.WorkoutPlanId), ct) ||
            await db.WorkoutSessionExercises.AnyAsync(item => exerciseIds.Contains(item.ExerciseId) &&
                !sessionIds.Contains(item.WorkoutSessionId), ct))
            return Results.Conflict(new { Error = "A member-owned plan or exercise is referenced elsewhere. Review it before removing this account." });

        await db.Set<AppPreference>().Where(item => item.OwnerId == userId ||
            (item.Category == "workout-schedule" && assignmentIds.Contains(item.OwnerId))).ExecuteDeleteAsync(ct);
        await db.WorkoutSessionSets.Where(item => sessionExercises.Select(exercise => exercise.Id)
            .Contains(item.WorkoutSessionExerciseId)).ExecuteDeleteAsync(ct);
        await sessionExercises.ExecuteDeleteAsync(ct);
        await sessions.ExecuteDeleteAsync(ct);
        await assignments.ExecuteDeleteAsync(ct);
        await plans.ExecuteDeleteAsync(ct);
        await db.ExerciseFavourites.Where(item => item.UserId == userId || exerciseIds.Contains(item.ExerciseId)).ExecuteDeleteAsync(ct);
        await db.ExerciseReviewAudits.Where(item => exerciseIds.Contains(item.ExerciseId)).ExecuteDeleteAsync(ct);
        await exercises.ExecuteDeleteAsync(ct);
        await profiles.ExecuteDeleteAsync(ct);
        await db.Users.Where(user => user.Id == userId).ExecuteDeleteAsync(ct);

        request.ApplicationErasedAtUtc = clock.GetUtcNow();
        request.ApplicationErasedBy = officerId;
        await db.SaveChangesAsync(ct);
        return Results.Ok(Status(request));
    }
}
