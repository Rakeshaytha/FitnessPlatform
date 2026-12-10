using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed class WorkoutSessionReports(IWorkoutSessionChangeStore store, TimeProvider clock)
{
    public async Task<WorkoutSessionChangeResult> GetWorkoutSessionHistoryAsync(
        Guid? userId,
        CancellationToken cancellationToken,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        string? status = null,
        Guid? workoutPlanId = null,
        int pageNumber = 1,
        int pageSize = 20, string? search = null, bool cardioOnly = false)
    {
        var request = new WorkoutSessionHistoryRequest
        {
            FromDate = fromDate,
            ToDate = toDate,
            Status = status,
            Search = search?.Trim(),
            CardioOnly = cardioOnly,
            WorkoutPlanId = workoutPlanId,
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        var error = request.Search?.Length > 120 ? "Use 120 characters or fewer for search." : WorkoutSessionHistoryValidator.Validate(request);
        if (error is not null)
        {
            return WorkoutSessionChangeResult.BadRequest(new { Error = error, Code = "INVALID_WORKOUT_SESSION_HISTORY_FILTER" });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var (total, page) = await store.ReadHistoryAsync(profileId.Value, request, cancellationToken);
        var totalPages = (int)Math.Ceiling((double)total / request.PageSize);

        return WorkoutSessionChangeResult.Ok(new WorkoutSessionHistoryResponse
        {
            PageNumber = request.PageNumber,
            PageSize = request.PageSize,
            TotalRecords = total,
            TotalPages = totalPages,
            HasPreviousPage = request.PageNumber > 1,
            HasNextPage = request.PageNumber < totalPages,
            Sessions = page.Select(WorkoutSessionResponseMapper.MapSessionResponse).ToList()
        });
    }

    public async Task<WorkoutSessionChangeResult> GetWorkoutSessionSummaryAsync(
        Guid sessionId,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Workout session ID is required.", Code = "INVALID_WORKOUT_SESSION_ID" });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var session = await store.ReadOwnedSessionAsync(profileId.Value, sessionId, cancellationToken);
        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Workout session not found.", Code = "WORKOUT_SESSION_NOT_FOUND" });
        }

        var summary = WorkoutSessionResponseMapper.MapSessionSummaryResponse(session);
        if (session.Status == WorkoutSessionStatuses.Completed)
        {
            var workingSets = session.Exercises
                .Where(exercise => exercise.Status == WorkoutSessionExerciseStatuses.Completed)
                .SelectMany(exercise => exercise.Sets
                    .Where(set => set.Status == WorkoutSessionSetStatuses.Completed &&
                        set.SetType == WorkoutSessionSetTypes.Working && set.ActualReps > 0 && set.ActualWeightKg.HasValue)
                    .Select(set => new
                    {
                        exercise.ExerciseId, exercise.ExerciseName,
                        Weight = set.ActualWeightKg!.Value, Reps = set.ActualReps!.Value
                    })).ToList();
            if (workingSets.Count > 0)
            {
                var benchmarks = await store.ReadRepBenchmarksAsync(profileId.Value,
                    workingSets.Select(set => set.ExerciseId).Distinct().ToArray(), session.StartedAtUtc, cancellationToken);
                var previousBest = benchmarks.ToDictionary(item => (item.ExerciseId, item.WeightKg), item => item.Reps);
                summary.Improvement = workingSets
                    .Where(set => previousBest.TryGetValue((set.ExerciseId, set.Weight), out var reps) && set.Reps > reps)
                    .Select(set => new WorkoutImprovement(set.ExerciseName, set.Weight,
                        set.Reps - previousBest[(set.ExerciseId, set.Weight)], true))
                    .OrderByDescending(item => item.ExtraReps)
                    .ThenBy(item => item.ExerciseName)
                    .FirstOrDefault();
            }
        }
        return WorkoutSessionChangeResult.Ok(summary);
    }

    public async Task<WorkoutSessionChangeResult> GetPersonalRecordExercisesAsync(
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var exercises = await store.ReadRecordExercisesAsync(profileId.Value, cancellationToken);

        return WorkoutSessionChangeResult.Ok(exercises);
    }

    public async Task<WorkoutSessionChangeResult> GetWorkoutPersonalRecordsAsync(
        Guid exerciseId,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (exerciseId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Exercise ID is required.", Code = "INVALID_EXERCISE_ID" });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var records = await store.ReadPersonalRecordsAsync(profileId.Value, exerciseId, cancellationToken);

        return records is null ? WorkoutSessionChangeResult.NoContent() : WorkoutSessionChangeResult.Ok(records);
    }

    public async Task<WorkoutSessionChangeResult> GetAnalyticsAsync(Guid? userId, DateOnly? fromDate, DateOnly? toDate,
        WorkoutAnalyticsGrouping grouping, WorkoutAnalyticsInterval interval, Guid? assignmentId, CancellationToken ct, string? timeZoneId = null)
    {
        if (userId is null) return WorkoutSessionChangeResult.Unauthorized();
        var zone = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            if (timeZoneId.Length > 128 || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var requestedZone))
                return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose a valid time zone." });
            zone = requestedZone;
        }
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var to = toDate ?? today;
        var from = fromDate ?? DateOnly.FromDayNumber(Math.Max(0, to.DayNumber - 83));
        if (from > to || to.DayNumber - from.DayNumber > 365 || !Enum.IsDefined(grouping) || !Enum.IsDefined(interval))
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose a valid grouping, interval and date range of up to 366 days." });

        var profile = await store.GetMemberProfileIdAsync(userId.Value, ct);
        if (profile is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        if (assignmentId is Guid id && await store.FindOwnedAssignmentAsync(profile.Value, id, ct) is null)
            return WorkoutSessionChangeResult.NotFound(new { Error = "Workout plan not found." });
        var sets = await store.ReadAnalyticsAsync(profile.Value, from, to, assignmentId, ct);
        var assignments = await store.ReadAnalyticsAssignmentsAsync(profile.Value, to, ct);
        var sessionsFrom = today >= from && today <= to
            ? DateOnly.FromDayNumber(Math.Min(from.DayNumber, Math.Max(0, today.DayNumber - 6)))
            : from;
        var sessions = await store.ReadAnalyticsPlanSessionsAsync(profile.Value, sessionsFrom, to, ct);
        var report = WorkoutAnalytics.Build(sets, from, to, grouping, interval);
        return WorkoutSessionChangeResult.Ok(report with
        {
            PlanAdherence = WorkoutPlanFollowThrough.Build(assignments.Where(item => !assignmentId.HasValue || item.Id == assignmentId.Value), sessions, from, to, today)
        });
    }

    public async Task<WorkoutSessionChangeResult> GetExerciseTrendAsync(Guid exerciseId, Guid? userId, CancellationToken ct,
        DateOnly? from = null, DateOnly? to = null, Guid? assignmentId = null)
    {
        if (userId is null) return WorkoutSessionChangeResult.Unauthorized();
        if (exerciseId == Guid.Empty) return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose an exercise." });
        var profile = await store.GetMemberProfileIdAsync(userId.Value, ct);
        if (profile is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        if (from > to) return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose an end date on or after the start date." });
        return WorkoutSessionChangeResult.Ok(await store.ReadExerciseTrendAsync(profile.Value, exerciseId, ct, from, to, assignmentId));
    }

    public async Task<WorkoutSessionChangeResult> GetWorkoutProgressionAsync(
        Guid exerciseId,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (exerciseId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Exercise ID is required.", Code = "INVALID_EXERCISE_ID" });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var exercise = await store.ReadProgressionExerciseAsync(profileId.Value, exerciseId, cancellationToken);

        if (exercise is null)
        {
            return WorkoutSessionChangeResult.NoContent();
        }

        var workingSets = exercise.Sets.Where(x =>
            x.Status == WorkoutSessionSetStatuses.Completed && x.SetType == WorkoutSessionSetTypes.Working).ToArray();
        var comparableSets = workingSets.Where(x => x.ActualWeightKg is > 0 && x.ActualReps is > 0).ToArray();
        if (exercise.PlannedReps <= 0 || comparableSets.Length == 0)
        {
            return WorkoutSessionChangeResult.NoContent();
        }

        var baselineWeight = comparableSets.Min(x => x.ActualWeightKg!.Value);
        var hitTargets = comparableSets.Length >= exercise.PlannedSets &&
            workingSets.Length == comparableSets.Length &&
            comparableSets.All(x => x.ActualReps >= exercise.PlannedReps);
        return WorkoutSessionChangeResult.Ok(new WorkoutExerciseProgressionResponse(
            exerciseId, exercise.WorkoutSessionId, exercise.PlannedSets, exercise.PlannedReps,
            comparableSets.Length, baselineWeight, hitTargets ? "ConsiderIncreasingLoad" : "MaintainLoad"));
    }
}
