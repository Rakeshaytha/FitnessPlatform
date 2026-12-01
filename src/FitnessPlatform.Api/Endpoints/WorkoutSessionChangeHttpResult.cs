using FitnessPlatform.Application.WorkoutSessions;

namespace FitnessPlatform.Api.Endpoints;

internal static class WorkoutSessionChangeHttpResult
{
    internal static IResult ToHttpResult(this WorkoutSessionChangeResult result) => result.Status switch
    {
        WorkoutSessionChangeStatus.Ok => Results.Ok(result.Value),
        WorkoutSessionChangeStatus.Created => Results.Created($"/api/member/workout-sessions/{result.SessionId}", result.Value),
        WorkoutSessionChangeStatus.NoContent => Results.NoContent(),
        WorkoutSessionChangeStatus.Invalid => Results.BadRequest(result.Value),
        WorkoutSessionChangeStatus.Missing => Results.NotFound(result.Value),
        WorkoutSessionChangeStatus.Conflict => Results.Conflict(result.Value),
        WorkoutSessionChangeStatus.Unauthenticated => Results.Unauthorized(),
        _ => throw new InvalidOperationException("Unexpected workout session outcome.")
    };
}
