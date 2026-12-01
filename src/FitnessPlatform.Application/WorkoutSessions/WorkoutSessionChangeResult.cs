namespace FitnessPlatform.Application.WorkoutSessions;

public enum WorkoutSessionChangeStatus { Ok, Created, NoContent, Invalid, Missing, Conflict, Unauthenticated }

public sealed record WorkoutSessionChangeResult(WorkoutSessionChangeStatus Status, object? Value = null, Guid? SessionId = null)
{
    internal static WorkoutSessionChangeResult Ok(object value) => new(WorkoutSessionChangeStatus.Ok, value);
    internal static WorkoutSessionChangeResult Created(Guid sessionId, object value) => new(WorkoutSessionChangeStatus.Created, value, sessionId);
    internal static WorkoutSessionChangeResult NoContent() => new(WorkoutSessionChangeStatus.NoContent);
    internal static WorkoutSessionChangeResult BadRequest(object error) => new(WorkoutSessionChangeStatus.Invalid, error);
    internal static WorkoutSessionChangeResult NotFound(object error) => new(WorkoutSessionChangeStatus.Missing, error);
    internal static WorkoutSessionChangeResult Conflict(object error) => new(WorkoutSessionChangeStatus.Conflict, error);
    internal static WorkoutSessionChangeResult Unauthorized() => new(WorkoutSessionChangeStatus.Unauthenticated);
}
