using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

public static partial class WorkoutSessionEndpoints
{
    private static async Task<IResult> ApplySubstitutionAsync(Guid sessionId, Guid exerciseId,
        ApplyWorkoutSubstitutionRequest request, HttpContext http, FitnessPlatformDbContext db,
        ExerciseCatalogLibraryService catalog, WorkoutSessionChanges changes, TimeProvider clock, CancellationToken ct)
    {
        if (GetAuthenticatedUserId(http) is not Guid userId)
            return Results.Unauthorized();
        if (!WorkoutSessionRequestValidator.TryDecodeRowVersion(request.RowVersion, out var revision) ||
            request.ExerciseId == Guid.Empty || request.Equipment is null ||
            request.Equipment.Length > 50 || request.Equipment.Any(item => item is null || item.Length > 100))
            return Results.BadRequest(new { Error = "Select a valid replacement and reload the workout if needed." });

        var row = await db.WorkoutSessionExercises
            .Include(item => item.Exercise)
            .Include(item => item.WorkoutSession).ThenInclude(session => session.UserProfile)
            .Include(item => item.WorkoutSession).ThenInclude(session => session.WorkoutPlan)
            .SingleOrDefaultAsync(item => item.Id == exerciseId && item.WorkoutSessionId == sessionId &&
                item.WorkoutSession.UserProfile.UserId == userId, ct);
        if (row is null)
            return Results.NotFound();
        var session = row.WorkoutSession;
        if (!revision.SequenceEqual(session.RowVersion) || row.Status != "Pending" || session.Status != "InProgress")
            return Results.Conflict(new { Error = "This workout changed. Reload it before choosing a substitute." });
        if (MemberPlanningEligibility.RequiresSafetyReview(session.UserProfile.PlanningInjuries))
            return Results.Conflict(new { Error = "Review your movement restrictions before choosing a substitute." });

        var location = session.WorkoutPlan?.TrainingLocation ?? row.Exercise.TrainingLocation;
        var choices = await catalog.FindWorkoutSubstitutionsAsync(row.Exercise, location,
            request.Equipment.Select(item => item.Trim()).ToArray(), ct, row.PlannedDurationSeconds);
        if (!choices.Any(option => option.Id == request.ExerciseId))
            return Results.Conflict(new { Error = "The selected replacement no longer matches this workout." });

        var substitute = await db.Exercises.SingleAsync(item => item.Id == request.ExerciseId, ct);
        row.Exercise = substitute;
        row.ExerciseId = substitute.Id;
        row.ExerciseCode = substitute.Code;
        row.ExerciseName = substitute.Name;
        row.MuscleGroup = substitute.MuscleGroup;
        row.Equipment = substitute.Equipment;
        row.ExerciseInstructions = substitute.Instructions;
        row.PlannedNotes = null;
        row.UpdatedAtUtc = session.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        db.Entry(session).Property(item => item.RowVersion).OriginalValue = revision;
        db.Entry(session).Property(item => item.UpdatedAtUtc).IsModified = true;
        await db.SaveChangesAsync(ct);
        return (await changes.GetWorkoutSessionByIdAsync(sessionId, userId, ct)).ToHttpResult();
    }

    private static async Task<IResult> FindSubstitutionsAsync(Guid sessionId, Guid exerciseId,
        [Microsoft.AspNetCore.Mvc.FromQuery] string[] equipment, bool? master, HttpContext http,
        FitnessPlatformDbContext db, ExerciseCatalogLibraryService catalog, CancellationToken ct)
    {
        if (GetAuthenticatedUserId(http) is not Guid userId)
            return Results.Unauthorized();

        var exercise = await db.WorkoutSessionExercises.AsNoTracking()
            .Where(row => row.Id == exerciseId && row.WorkoutSessionId == sessionId &&
                row.WorkoutSession.UserProfile.UserId == userId)
            .Select(row => new
            {
                row.Exercise,
                row.PlannedDurationSeconds,
                ExerciseStatus = row.Status,
                SessionStatus = row.WorkoutSession.Status,
                Injuries = row.WorkoutSession.UserProfile.PlanningInjuries,
                Location = row.WorkoutSession.WorkoutPlan == null ? row.Exercise.TrainingLocation :
                    row.WorkoutSession.WorkoutPlan.TrainingLocation
            }).SingleOrDefaultAsync(ct);

        if (exercise is null)
            return Results.NotFound();
        if (exercise.ExerciseStatus != "Pending" || exercise.SessionStatus != "InProgress")
            return Results.Conflict(new { Error = "Substitutions are available before starting an exercise in an active workout." });
        if (MemberPlanningEligibility.RequiresSafetyReview(exercise.Injuries))
            return Results.Conflict(new { Error = "Review your movement restrictions before choosing a substitute." });

        if (master == true)
            return Results.Ok(await catalog.GetWorkoutSubstitutionMasterAsync(exercise.Exercise, exercise.Location,
                exercise.PlannedDurationSeconds, ct));

        return Results.Ok(await catalog.FindWorkoutSubstitutionsAsync(exercise.Exercise, exercise.Location,
            equipment.Select(item => item.Trim()).ToArray(), ct, exercise.PlannedDurationSeconds));
    }
}
