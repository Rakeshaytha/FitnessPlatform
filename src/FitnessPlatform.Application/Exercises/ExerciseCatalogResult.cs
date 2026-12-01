namespace FitnessPlatform.Application.Exercises;

public enum ExerciseCatalogOutcome
{
    Ok,
    Created,
    NoContent,
    Invalid,
    Missing,
    Conflict,
    Unauthenticated
}

public sealed record ExerciseCatalogResult(ExerciseCatalogOutcome Outcome, object? Value = null)
{
    internal static ExerciseCatalogResult Ok(object value) => new(ExerciseCatalogOutcome.Ok, value);
    internal static ExerciseCatalogResult Created(object value) => new(ExerciseCatalogOutcome.Created, value);
    internal static ExerciseCatalogResult NoContent() => new(ExerciseCatalogOutcome.NoContent);
    internal static ExerciseCatalogResult BadRequest(object error) => new(ExerciseCatalogOutcome.Invalid, error);
    internal static ExerciseCatalogResult NotFound(object? error = null) => new(ExerciseCatalogOutcome.Missing, error);
    internal static ExerciseCatalogResult Conflict(object error) => new(ExerciseCatalogOutcome.Conflict, error);
    internal static ExerciseCatalogResult Unauthorized() => new(ExerciseCatalogOutcome.Unauthenticated);
}
