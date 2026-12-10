using FitnessPlatform.Application.WorkoutSessions;

namespace FitnessPlatform.Api.Endpoints;

public static partial class WorkoutSessionEndpoints
{
    private static async Task<IResult> GetWorkoutSessionHistoryAsync(
        HttpContext httpContext,
        WorkoutSessionReports reports,
        CancellationToken cancellationToken,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        string? status = null,
        Guid? workoutPlanId = null,
        int pageNumber = 1,
        int pageSize = 20, string? search = null, bool cardioOnly = false) =>
        (await reports.GetWorkoutSessionHistoryAsync(GetAuthenticatedUserId(httpContext), cancellationToken, fromDate, toDate, status, workoutPlanId, pageNumber, pageSize, search, cardioOnly)).ToHttpResult();

    private static async Task<IResult> GetWorkoutSessionSummaryAsync(
        Guid sessionId,
        HttpContext httpContext,
        WorkoutSessionReports reports,
        CancellationToken cancellationToken) =>
        (await reports.GetWorkoutSessionSummaryAsync(sessionId, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> GetPersonalRecordExercisesAsync(
        HttpContext httpContext,
        WorkoutSessionReports reports,
        CancellationToken cancellationToken) =>
        (await reports.GetPersonalRecordExercisesAsync(GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> GetWorkoutPersonalRecordsAsync(
        Guid exerciseId,
        HttpContext httpContext,
        WorkoutSessionReports reports,
        CancellationToken cancellationToken) =>
        (await reports.GetWorkoutPersonalRecordsAsync(exerciseId, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> GetWorkoutProgressionAsync(
        Guid exerciseId,
        HttpContext httpContext,
        WorkoutSessionReports reports,
        CancellationToken cancellationToken) =>
        (await reports.GetWorkoutProgressionAsync(exerciseId, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();
}
