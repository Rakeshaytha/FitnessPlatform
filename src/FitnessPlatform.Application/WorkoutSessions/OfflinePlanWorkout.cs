using System.Security.Cryptography;
using System.Text.Json;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed partial class WorkoutSessionChanges
{
    public async Task<WorkoutSessionChangeResult> FinishOfflineWorkoutAsync(
        FinishOfflineWorkoutRequest request, Guid? userId, CancellationToken ct)
    {
        if (userId is not Guid user) return WorkoutSessionChangeResult.Unauthorized();
        if (request.SessionId == Guid.Empty || request.AssignmentId == Guid.Empty ||
            request.PlanId == Guid.Empty || request.DayId == Guid.Empty || request.PlanVersion < 1 ||
            request.Exercises is not { Count: > 0 and <= 100 } ||
            string.IsNullOrWhiteSpace(request.TimeZoneId) || request.TimeZoneId.Length > 100)
            return WorkoutSessionChangeResult.BadRequest(new { Error = "The offline workout is incomplete." });

        var profile = await store.GetMemberProfileIdAsync(user, ct);
        if (profile is not Guid profileId)
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });

        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        if (await store.ReadOwnedSessionAsync(profileId, request.SessionId, ct) is { } previous)
            return previous.OfflineSubmissionHash == hash
                ? WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(previous))
                : WorkoutSessionChangeResult.Conflict(new { Error = "The workout ID already belongs to a different submission." });

        var now = timeProvider.GetUtcNow();
        if (request.StartedAt > request.FinishedAt || request.FinishedAt > now.AddMinutes(5) ||
            request.StartedAt < now.AddYears(-1) || request.FinishedAt - request.StartedAt > TimeSpan.FromDays(1))
            return WorkoutSessionChangeResult.BadRequest(new { Error = "The recorded workout time is outside the supported range." });

        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(request.TimeZoneId); }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException)
        { return WorkoutSessionChangeResult.BadRequest(new { Error = "The workout time zone is invalid." }); }

        var assignment = await store.FindOwnedAssignmentAsync(profileId, request.AssignmentId, ct);
        if (assignment is null)
            return WorkoutSessionChangeResult.NotFound(new { Error = "The assigned workout plan was not found." });
        if (assignment.WorkoutPlanId != request.PlanId || assignment.WorkoutPlan.VersionNumber != request.PlanVersion)
            return WorkoutSessionChangeResult.Conflict(new { Error = "The saved plan version no longer matches this assignment." });

        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(request.StartedAt, zone).DateTime);
        if (date < assignment.StartDate || (assignment.EndDate is { } end && date > end))
            return WorkoutSessionChangeResult.Conflict(new { Error = "The recorded date is outside the assigned plan." });

        var day = await store.FindAssignedDayAsync(assignment.WorkoutPlanId, request.DayId, ct);
        if (day is null || day.IsRestDay || day.Exercises.Count == 0)
            return WorkoutSessionChangeResult.Conflict(new { Error = "The saved training day is unavailable." });

        var planned = day.Exercises.ToDictionary(item => item.Id);
        var submitted = new Dictionary<Guid, IReadOnlyList<LoggedExerciseSet>>();
        foreach (var log in request.Exercises)
        {
            if (log is null || !planned.TryGetValue(log.PlanExerciseId, out var target) ||
                log.Sets is not { Count: > 0 and <= 50 } || !submitted.TryAdd(log.PlanExerciseId, log.Sets))
                return WorkoutSessionChangeResult.BadRequest(new { Error = "The offline sets do not match the assigned training day." });

            var mode = ExerciseLoggingDefaults.ResolveMode(target.Exercise.Name, target.Exercise.ExerciseType,
                target.Exercise.Equipment, target.Exercise.TrackingMode, target.DurationSeconds);
            foreach (var set in log.Sets)
            {
                if (set is null) return WorkoutSessionChangeResult.BadRequest(new { Error = "A set is missing its measurements." });
                var error = WorkoutSessionSetValidator.ValidateMeasurements(set.Reps, set.WeightKg,
                    set.DurationSeconds, set.DistanceMeters, null, set.Rpe)
                    ?? WorkoutSessionRequestValidator.ValidateNotes(set.Notes)
                    ?? mode.ValidateSet(set.Reps, set.WeightKg, set.DurationSeconds);
                if (error is not null) return WorkoutSessionChangeResult.BadRequest(new { Error = error });
            }
        }

        var started = request.StartedAt.UtcDateTime;
        var finished = request.FinishedAt.UtcDateTime;
        var session = CreateSessionSnapshot(request.SessionId, profileId, assignment, day, date,
            request.TimeZoneId, started, allowIndependentExercises: true, notes: null);
        session.Status = WorkoutSessionStatuses.Completed;
        session.CompletedAtUtc = finished;
        session.TotalDurationSeconds = (int)(finished - started).TotalSeconds;
        session.OfflineSubmissionHash = hash;
        session.CreatedAtUtc = session.UpdatedAtUtc = now.UtcDateTime;

        foreach (var exercise in session.Exercises)
        {
            exercise.CreatedAtUtc = exercise.UpdatedAtUtc = now.UtcDateTime;
            if (!submitted.TryGetValue(exercise.WorkoutPlanExerciseId!.Value, out var sets))
            {
                exercise.Status = WorkoutSessionExerciseStatuses.Skipped;
                exercise.SkippedAtUtc = finished;
                continue;
            }

            exercise.Status = WorkoutSessionExerciseStatuses.Completed;
            exercise.StartedAtUtc = started;
            exercise.CompletedAtUtc = finished;
            exercise.Sets = sets.Select((set, index) => new WorkoutSessionSet
            {
                SetNumber = index + 1,
                Status = WorkoutSessionSetStatuses.Completed,
                ActualReps = set.Reps,
                ActualWeightKg = set.WeightKg,
                ActualDurationSeconds = set.DurationSeconds,
                ActualDistanceMeters = set.DistanceMeters,
                Rpe = set.Rpe,
                Notes = WorkoutSessionRequestValidator.NormalizeNotes(set.Notes),
                CompletedAtUtc = finished,
                CreatedAtUtc = now.UtcDateTime,
                UpdatedAtUtc = now.UtcDateTime
            }).ToList();
        }

        await store.AddSessionAsync(session, ct);
        foreach (var exercise in session.Exercises)
            exercise.Exercise = planned[exercise.WorkoutPlanExerciseId!.Value].Exercise;

        return WorkoutSessionChangeResult.Created(session.Id, WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }
}
