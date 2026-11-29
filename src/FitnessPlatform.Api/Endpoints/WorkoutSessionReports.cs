using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

public static partial class WorkoutSessionEndpoints
{
    private static async Task<IResult> GetWorkoutSessionHistoryAsync(
        HttpContext httpContext,
        FitnessPlatformDbContext db,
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


        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        var error = WorkoutSessionHistoryValidator.Validate(request);
        if (error is not null)
        {
            return Results.BadRequest(new { Error = error, Code = "INVALID_WORKOUT_SESSION_HISTORY_FILTER" });
        }

        var profileId = await GetMemberProfileIdAsync(db, userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var query = db.WorkoutSessions.AsNoTracking().Where(x =>
            x.UserProfileId == profileId.Value &&
            (x.Status == WorkoutSessionStatuses.Completed || x.Status == WorkoutSessionStatuses.Cancelled) &&
            (!request.FromDate.HasValue || x.WorkoutDate >= request.FromDate.Value) &&
            (!request.ToDate.HasValue || x.WorkoutDate <= request.ToDate.Value) &&
            (request.Status == null || x.Status == request.Status) &&
            (!request.WorkoutPlanId.HasValue || x.WorkoutPlanId == request.WorkoutPlanId.Value));

        var total = await query.CountAsync(cancellationToken);
        var page = await query.OrderByDescending(x => x.WorkoutDate)
            .ThenByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id)
            .Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize)
            .Include(x => x.Exercises).ThenInclude(x => x.Sets).AsSingleQuery()
            .ToListAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling((double)total / request.PageSize);

        return Results.Ok(new WorkoutSessionHistoryResponse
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

    private static async Task<IResult> GetWorkoutSessionSummaryAsync(
        Guid sessionId,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new { Error = "Workout session ID is required.", Code = "INVALID_WORKOUT_SESSION_ID" });
        }

        var profileId = await GetMemberProfileIdAsync(db, userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var session = await db.WorkoutSessions.AsNoTracking().AsSingleQuery()
            .Include(x => x.Exercises).ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(x => x.Id == sessionId && x.UserProfileId == profileId.Value, cancellationToken);
        if (session is null)
        {
            return Results.NotFound(new { Error = "Workout session not found.", Code = "WORKOUT_SESSION_NOT_FOUND" });
        }

        return Results.Ok(WorkoutSessionResponseMapper.MapSessionSummaryResponse(session));
    }

    private static async Task<IResult> GetPersonalRecordExercisesAsync(
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        var profileId = await GetMemberProfileIdAsync(db, userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var exercises = await CompletedExerciseHistory(db, profileId.Value)
            .Where(x => x.Sets.Any(set => set.Status == WorkoutSessionSetStatuses.Completed))
            .Select(x => new { x.ExerciseId, ExerciseName = x.Exercise.Name })
            .Distinct()
            .OrderBy(x => x.ExerciseName).ThenBy(x => x.ExerciseId)
            .Select(x => new WorkoutPersonalRecordExerciseResponse(x.ExerciseId, x.ExerciseName))
            .ToListAsync(cancellationToken);

        return Results.Ok(exercises);
    }

    private static async Task<IResult> GetWorkoutPersonalRecordsAsync(
        Guid exerciseId,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (exerciseId == Guid.Empty)
        {
            return Results.BadRequest(new { Error = "Exercise ID is required.", Code = "INVALID_EXERCISE_ID" });
        }

        var profileId = await GetMemberProfileIdAsync(db, userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var records = await CompletedExerciseHistory(db, profileId.Value).Where(x => x.ExerciseId == exerciseId)
            .SelectMany(x => x.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed))
            .GroupBy(x => x.WorkoutSessionExercise.ExerciseId)
            .Select(x => new WorkoutExercisePersonalRecordsResponse(
                x.Key,
                x.Max(set => set.ActualWeightKg),
                x.Max(set => set.ActualReps),
                x.Max(set => set.ActualDurationSeconds),
                x.Max(set => set.ActualDistanceMeters),
                x.Max(set => set.ActualWeightKg * set.ActualReps)))
            .SingleOrDefaultAsync(cancellationToken);

        return records is null ? Results.NoContent() : Results.Ok(records);
    }

    private static async Task<IResult> GetWorkoutProgressionAsync(
        Guid exerciseId,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (exerciseId == Guid.Empty)
        {
            return Results.BadRequest(new { Error = "Exercise ID is required.", Code = "INVALID_EXERCISE_ID" });
        }

        var profileId = await GetMemberProfileIdAsync(db, userId.Value, cancellationToken);
        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var exercise = await CompletedExerciseHistory(db, profileId.Value).Where(x => x.ExerciseId == exerciseId)
            .OrderByDescending(x => x.WorkoutSession.CompletedAtUtc)
            .ThenByDescending(x => x.CompletedAtUtc).ThenByDescending(x => x.Id)
            .Include(x => x.Sets)
            .FirstOrDefaultAsync(cancellationToken);

        if (exercise is null)
        {
            return Results.NoContent();
        }

        var workingSets = exercise.Sets.Where(x =>
            x.Status == WorkoutSessionSetStatuses.Completed && x.SetType == WorkoutSessionSetTypes.Working).ToArray();
        var comparableSets = workingSets.Where(x => x.ActualWeightKg is > 0 && x.ActualReps is > 0).ToArray();
        if (exercise.PlannedReps <= 0 || comparableSets.Length == 0)
        {
            return Results.NoContent();
        }

        var baselineWeight = comparableSets.Min(x => x.ActualWeightKg!.Value);
        var hitTargets = comparableSets.Length >= exercise.PlannedSets &&
            workingSets.Length == comparableSets.Length &&
            comparableSets.All(x => x.ActualReps >= exercise.PlannedReps);
        return Results.Ok(new WorkoutExerciseProgressionResponse(
            exerciseId, exercise.WorkoutSessionId, exercise.PlannedSets, exercise.PlannedReps,
            comparableSets.Length, baselineWeight, hitTargets ? "ConsiderIncreasingLoad" : "MaintainLoad"));
    }

    private static IQueryable<WorkoutSessionExercise> CompletedExerciseHistory(
        FitnessPlatformDbContext db, Guid profileId)
    {
        return db.Set<WorkoutSessionExercise>().AsNoTracking().Where(x =>
            x.Status == WorkoutSessionExerciseStatuses.Completed &&
            x.WorkoutSession.UserProfileId == profileId &&
            x.WorkoutSession.Status == WorkoutSessionStatuses.Completed);
    }
}
