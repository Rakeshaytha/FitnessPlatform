using FitnessPlatform.Application.WorkoutPlans;

namespace FitnessPlatform.Api.Endpoints;

internal static class AdminTrainingHttpResult
{
    internal static IResult ToHttpResult(this AdminTrainingResult result) => result.Status switch
    {
        AdminTrainingStatus.Ok => Results.Ok(result.Value),
        AdminTrainingStatus.Created when result.CreatedPlanId is Guid id =>
            Results.Created($"/api/admin/workout-plans/{id}{result.ChildPath}", result.Value),
        AdminTrainingStatus.Created => Results.Json(result.Value, statusCode: StatusCodes.Status201Created),
        AdminTrainingStatus.NoContent => Results.NoContent(),
        AdminTrainingStatus.Missing when result.Value is null => Results.NotFound(),
        AdminTrainingStatus.Invalid => Results.BadRequest(result.Value),
        AdminTrainingStatus.Missing => Results.NotFound(result.Value),
        AdminTrainingStatus.Conflict => Results.Conflict(result.Value),
        AdminTrainingStatus.Unauthenticated => Results.Unauthorized(),
        _ => throw new InvalidOperationException("Unexpected admin Training outcome.")
    };
}
