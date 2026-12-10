using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed class SyncedWorkoutUsage(IWorkoutSessionChangeStore store, TimeProvider clock)
{
    public async Task<WorkoutSessionChangeResult> OptionsAsync(Guid userId, Guid sessionId, Guid exerciseId, CancellationToken ct)
    {
        if (await store.GetMemberProfileIdAsync(userId, ct) is not Guid profileId ||
            await store.ReadOwnedSessionAsync(profileId, sessionId, ct) is not { } session)
            return WorkoutSessionChangeResult.NotFound(new { Error = "Workout session not found." });

        var exercise = session.Exercises.SingleOrDefault(item => item.Id == exerciseId);
        return EligibleActivity(session, exercise) is { } activity
            ? WorkoutSessionChangeResult.Ok(await store.ReadUnusedHealthWorkoutsAsync(profileId, session.WorkoutDate, activity, ct))
            : WorkoutSessionChangeResult.Ok(Array.Empty<SyncedWorkoutOption>());
    }

    public async Task<WorkoutSessionChangeResult> ApplyAsync(Guid userId, Guid sessionId, Guid exerciseId,
        UseSyncedWorkoutRequest request, CancellationToken ct)
    {
        if (!WorkoutSessionRequestValidator.TryDecodeRowVersion(request.RowVersion, out var version) || request.ImportedWorkoutId == Guid.Empty)
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose an imported workout and reload the plan if it has changed." });
        if (await store.GetMemberProfileIdAsync(userId, ct) is not Guid profileId ||
            await store.FindSessionForChangeAsync(profileId, sessionId, ct) is not { } session)
            return WorkoutSessionChangeResult.NotFound(new { Error = "Workout session not found." });

        var exercise = session.Exercises.SingleOrDefault(item => item.Id == exerciseId);
        if (exercise?.ImportedWorkoutId == request.ImportedWorkoutId)
            return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));

        if (!session.RowVersion.SequenceEqual(version))
            return WorkoutSessionChangeResult.Conflict(new { Error = "The workout changed. Reload it and try again." });

        if (EligibleActivity(session, exercise) is not { } activity || exercise is null)
            return WorkoutSessionChangeResult.Conflict(new { Error = "This exercise already has entries or cannot use a synced workout." });

        var options = await store.ReadUnusedHealthWorkoutsAsync(profileId, session.WorkoutDate, activity, ct);
        var selected = options.SingleOrDefault(item => item.Id == request.ImportedWorkoutId);
        if (selected is null)
            return WorkoutSessionChangeResult.Conflict(new { Error = "That imported workout is no longer available for this exercise." });

        var now = clock.GetUtcNow().UtcDateTime;
        var working = exercise.Sets.Where(item => item.Status == WorkoutSessionSetStatuses.Pending &&
            item.SetType == WorkoutSessionSetTypes.Working).MinBy(item => item.SetNumber);
        if (working is null)
        {
            working = new WorkoutSessionSet
            {
                WorkoutSessionExerciseId = exercise.Id, WorkoutSessionExercise = exercise,
                SetNumber = exercise.Sets.Select(set => set.SetNumber).DefaultIfEmpty().Max() + 1,
                CreatedAtUtc = now
            };
            exercise.Sets.Add(working);
            store.AddSet(working);
        }

        working.ActualDurationSeconds = selected.DurationSeconds;
        working.ActualDistanceMeters = selected.DistanceMeters;
        working.Status = WorkoutSessionSetStatuses.Completed;
        working.CompletedAtUtc = working.UpdatedAtUtc = now;
        foreach (var pending in exercise.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Pending))
        {
            pending.Status = WorkoutSessionSetStatuses.Skipped;
            pending.SkippedAtUtc = pending.UpdatedAtUtc = now;
        }

        exercise.ImportedWorkoutId = selected.Id;
        exercise.ImportedHealthSource = selected.Source;
        exercise.Status = WorkoutSessionExerciseStatuses.Completed;
        exercise.StartedAtUtc ??= selected.StartedAtUtc <= now ? selected.StartedAtUtc : now;
        exercise.CompletedAtUtc = exercise.UpdatedAtUtc = now;
        await store.SaveChangeAsync(session, version, now, ct);
        return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static string? EligibleActivity(WorkoutSession session, WorkoutSessionExercise? exercise)
    {
        if (session.Status != WorkoutSessionStatuses.InProgress || session.WorkoutPlanId is null ||
            exercise is null || exercise.Status is not (WorkoutSessionExerciseStatuses.Pending or WorkoutSessionExerciseStatuses.InProgress) ||
            exercise.Sets.Any(set => set.Status == WorkoutSessionSetStatuses.Completed ||
                set.ActualReps.HasValue || set.ActualWeightKg.HasValue || set.ActualDurationSeconds.HasValue ||
                set.ActualDistanceMeters.HasValue || set.ActualRestSeconds.HasValue || set.Rpe.HasValue || !string.IsNullOrWhiteSpace(set.Notes)))
            return null;

        return WearableExercise.Activity(exercise.ExerciseName, exercise.Exercise?.ExerciseType, exercise.Exercise?.TrackingMode);
    }
}
