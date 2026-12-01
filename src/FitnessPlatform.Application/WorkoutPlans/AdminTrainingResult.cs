namespace FitnessPlatform.Application.WorkoutPlans;

public enum AdminTrainingStatus { Ok, Created, Invalid, Missing, Conflict, Unauthenticated, NoContent }

public sealed record AdminTrainingResult(AdminTrainingStatus Status, object? Value = null, Guid? CreatedPlanId = null, string? ChildPath = null)
{
    internal static AdminTrainingResult Ok(object value) => new(AdminTrainingStatus.Ok, value);
    internal static AdminTrainingResult Created(object value) => new(AdminTrainingStatus.Created, value);
    internal static AdminTrainingResult CreatedPlan(Guid id, object value) => new(AdminTrainingStatus.Created, value, id);
    internal static AdminTrainingResult BadRequest(object error) => new(AdminTrainingStatus.Invalid, error);
    internal static AdminTrainingResult NotFound(object? error = null) => new(AdminTrainingStatus.Missing, error);
    internal static AdminTrainingResult Conflict(object error) => new(AdminTrainingStatus.Conflict, error);
    internal static AdminTrainingResult NoContent() => new(AdminTrainingStatus.NoContent);
    internal static AdminTrainingResult CreatedChild(Guid id, string path, object value) =>
        new(AdminTrainingStatus.Created, value, id, path);
    internal static AdminTrainingResult Unauthorized() => new(AdminTrainingStatus.Unauthenticated);
}
