using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed class DirectExerciseLogging(IWorkoutSessionChangeStore store, TimeProvider clock)
{
    public async Task<WorkoutSessionChangeResult> DeleteAsync(Guid? userId, Guid entryId, DeleteManualWorkoutRequest request, CancellationToken ct)
    {
        if (userId is null) return WorkoutSessionChangeResult.Unauthorized();
        if (entryId == Guid.Empty || !WorkoutSessionRequestValidator.TryDecodeRowVersion(request.RowVersion, out var revision))
            return WorkoutSessionChangeResult.BadRequest(new { Error = "The workout revision is required." });
        var profile = await store.GetMemberProfileIdAsync(userId.Value, ct);
        if (profile is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        if (await store.WasManualWorkoutDeletedAsync(profile.Value, entryId, ct)) return WorkoutSessionChangeResult.NoContent();

        var session = await store.FindSessionForChangeAsync(profile.Value, entryId, ct);
        if (session is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Workout not found." });
        if (session.WorkoutPlanId is not null || session.HealthSource is not null ||
            session.Status != WorkoutSessionStatuses.Completed || session.Exercises.Any(item => item.ImportedWorkoutId is not null))
            return WorkoutSessionChangeResult.Conflict(new { Error = "Only manually logged standalone workouts can be deleted here." });
        if (!session.RowVersion.SequenceEqual(revision))
            return WorkoutSessionChangeResult.Conflict(new { Error = "The workout changed. Refresh before deleting it.", Code = "CONCURRENCY_CONFLICT" });

        await store.DeleteManualWorkoutAsync(session, ct);
        return WorkoutSessionChangeResult.NoContent();
    }

    public async Task<WorkoutSessionChangeResult> LogAsync(Guid? userId, LogExerciseRequest request, CancellationToken ct)
    {
        if (userId is null) return WorkoutSessionChangeResult.Unauthorized();
        if (request.EntryId == Guid.Empty || request.ExerciseId == Guid.Empty || request.Sets is not { Count: > 0 and <= 50 } ||
            string.IsNullOrWhiteSpace(request.TimeZoneId) || request.TimeZoneId.Length > 100)
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose an exercise and enter 1 to 50 sets and a valid time zone." });

        foreach (var set in request.Sets)
        {
            if (set is null) return WorkoutSessionChangeResult.BadRequest(new { Error = "Enter values for every set." });
            var error = WorkoutSessionSetValidator.ValidateMeasurements(set.Reps, set.WeightKg, set.DurationSeconds, set.DistanceMeters, null, set.Rpe)
                ?? WorkoutSessionSetValidator.ValidateCompletedPerformance(set.Reps, set.DurationSeconds, set.DistanceMeters)
                ?? WorkoutSessionRequestValidator.ValidateNotes(set.Notes);
            if (error is not null) return WorkoutSessionChangeResult.BadRequest(new { Error = error });
        }

        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(request.TimeZoneId); }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException)
        { return WorkoutSessionChangeResult.BadRequest(new { Error = "Invalid or unsupported time zone." }); }

        var profile = await store.GetMemberProfileIdAsync(userId.Value, ct);
        if (profile is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });

        if (await store.WasManualWorkoutDeletedAsync(profile.Value, request.EntryId, ct))
            return WorkoutSessionChangeResult.Conflict(new { Error = "This workout was deleted.", Code = "WORKOUT_DELETED" });
        if (await store.ReadOwnedSessionAsync(profile.Value, request.EntryId, ct) is { } existing)
        {
            var recorded = existing.WorkoutPlanId is null ? existing.Exercises.SingleOrDefault() : null;
            if (recorded?.ExerciseId != request.ExerciseId || existing.TimeZoneId != request.TimeZoneId ||
                (request.RecordedAt is { } originalTime && existing.StartedAtUtc != originalTime.UtcDateTime) ||
                !recorded.Sets.OrderBy(set => set.SetNumber).Select(set => new LoggedExerciseSet(set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, set.ActualDistanceMeters)
                    { Rpe = set.Rpe, Notes = set.Notes })
                    .SequenceEqual(request.Sets))
                return WorkoutSessionChangeResult.Conflict(new { Error = "This entry ID was already used for a different workout log." });
            return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(existing));
        }

        var exercise = await store.ReadMemberExerciseAsync(request.ExerciseId, userId.Value, ct);
        if (exercise is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Exercise not found in your library." });

        if (exercise.TrackingMode is not null)
        {
            var mode = ExerciseLoggingDefaults.ResolveMode(exercise.Name, exercise.ExerciseType, exercise.Equipment, exercise.TrackingMode);
            var measurementError = request.Sets.Select(set => mode.ValidateSet(set.Reps, set.WeightKg, set.DurationSeconds))
                .FirstOrDefault(error => error is not null);
            if (measurementError is not null)
                return WorkoutSessionChangeResult.BadRequest(new { Error = measurementError });
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var recordedAt = request.RecordedAt?.UtcDateTime ?? now;
        if (recordedAt > now.AddMinutes(5) || recordedAt < now.AddYears(-1))
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Workout recording date is outside the supported range." });
        var loggedExercise = new WorkoutSessionExercise
        {
            ExerciseId = exercise.Id,
            ExerciseCode = exercise.Code,
            ExerciseName = exercise.Name,
            MuscleGroup = exercise.MuscleGroup,
            Equipment = exercise.Equipment,
            ExerciseInstructions = exercise.Instructions,
            ExerciseOrder = 1,
            PlannedSets = request.Sets.Count,
            Status = WorkoutSessionExerciseStatuses.Completed,
            StartedAtUtc = recordedAt,
            CompletedAtUtc = recordedAt,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Sets = request.Sets.Select((set, index) => new WorkoutSessionSet
            {
                SetNumber = index + 1,
                ActualReps = set.Reps,
                ActualWeightKg = set.WeightKg,
                ActualDurationSeconds = set.DurationSeconds,
                ActualDistanceMeters = set.DistanceMeters,
                Rpe = set.Rpe,
                Notes = set.Notes,
                Status = WorkoutSessionSetStatuses.Completed,
                CompletedAtUtc = recordedAt,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            }).ToList()
        };
        var session = new WorkoutSession
        {
            Id = request.EntryId,
            UserProfileId = profile.Value,
            WorkoutPlanName = "Logged from exercise library",
            WorkoutDayName = exercise.Name,
            WorkoutDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(recordedAt, zone)),
            TimeZoneId = request.TimeZoneId,
            Status = WorkoutSessionStatuses.Completed,
            StartedAtUtc = recordedAt,
            CompletedAtUtc = recordedAt,
            TotalDurationSeconds = request.Sets.Sum(set => set.DurationSeconds ?? 0),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Exercises = [loggedExercise]
        };

        await store.AddSessionAsync(session, ct);
        loggedExercise.Exercise = exercise;
        return WorkoutSessionChangeResult.Created(session.Id, WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }
}
