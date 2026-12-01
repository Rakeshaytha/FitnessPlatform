using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed class WorkoutSessionReports(IWorkoutSessionChangeStore store)
{
    public async Task<WorkoutSessionChangeResult> GetWorkoutSessionHistoryAsync(
        Guid? userId,
        CancellationToken cancellationToken,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        string? status = null,
        Guid? workoutPlanId = null,
        int pageNumber = 1,
        int pageSize = 20)
    {
        var request = new WorkoutSessionHistoryRequest
        {
            FromDate = fromDate,
            ToDate = toDate,
            Status = status,
            WorkoutPlanId = workoutPlanId,
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        var error = WorkoutSessionHistoryValidator.Validate(request);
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

        return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionSummaryResponse(session));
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

    public async Task<WorkoutSessionChangeResult> GetExerciseTrendAsync(Guid exerciseId, Guid? userId, CancellationToken ct)
    {
        if (userId is null) return WorkoutSessionChangeResult.Unauthorized();
        if (exerciseId == Guid.Empty) return WorkoutSessionChangeResult.BadRequest(new { Error = "Choose an exercise." });
        var profile = await store.GetMemberProfileIdAsync(userId.Value, ct);
        if (profile is null) return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        return WorkoutSessionChangeResult.Ok(await store.ReadExerciseTrendAsync(profile.Value, exerciseId, ct));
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
