using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Api.Endpoints;

internal static class ExerciseCatalogHttpResult
{
    internal static IResult ToHttpResult(this ExerciseCatalogResult result) => result.Outcome switch
    {
        ExerciseCatalogOutcome.Ok => Results.Ok(result.Value),
        ExerciseCatalogOutcome.Created when result.Value is ExerciseResponse exercise =>
            Results.Created($"/api/exercises/{exercise.Id}", exercise),
        ExerciseCatalogOutcome.NoContent => Results.NoContent(),
        ExerciseCatalogOutcome.Invalid => Results.BadRequest(result.Value),
        ExerciseCatalogOutcome.Missing => Results.NotFound(result.Value),
        ExerciseCatalogOutcome.Conflict => Results.Conflict(result.Value),
        ExerciseCatalogOutcome.Unauthenticated => Results.Unauthorized(),
        _ => throw new InvalidOperationException("Unexpected exercise catalog outcome.")
    };
}
