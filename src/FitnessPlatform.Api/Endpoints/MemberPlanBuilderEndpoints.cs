using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberPlanBuilderEndpoints
{
    public static void MapMemberPlanBuilder(this RouteGroupBuilder group)
    {
        group.MapGet("/catalog", ListAsync);
        group.MapGet("/categories", async (HttpContext http, MemberTrainingPlanService service, CancellationToken ct) =>
            ToHttpResult(await service.CategoriesAsync(ReadUserId(http), ct)));
        group.MapGet("/training", ListTrainingPlansAsync);
        group.MapGet("/training/{assignmentId:guid}", TrainingPlanDetailsAsync);
        group.MapGet("/{planId:guid}/preview", PreviewAsync);
        group.MapPost("/custom", CreateAsync).AddEndpointFilter<MarketPlanningFilter>().AddEndpointFilter<SerializableTransactionFilter>();
        group.MapPost("/{planId:guid}/select", SelectAsync).AddEndpointFilter<MarketPlanningFilter>().AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static async Task<IResult> ListAsync(int? page, bool? matchesDiet, bool? templatesOnly, bool? personalOnly,
        string? search, string? trainingLocation, string? muscleGroup, string? exerciseType,
        string? bodyPart, string? equipment, int? daysPerWeek,
        HttpContext http, MemberTrainingPlanService service, CancellationToken ct) =>
        ToHttpResult(await service.SearchAsync(ReadUserId(http),
            new MemberPlanSearch(page, matchesDiet, templatesOnly, personalOnly, search, trainingLocation, muscleGroup, exerciseType, bodyPart, equipment, daysPerWeek), ct));

    private static async Task<IResult> PreviewAsync(Guid planId, HttpContext http,
        MemberTrainingPlanService service, CancellationToken ct) =>
        ToHttpResult(await service.PreviewAsync(ReadUserId(http), planId, ct));

    private static async Task<IResult> ListTrainingPlansAsync(HttpContext http,
        MemberTrainingPlanService service, CancellationToken ct) =>
        ToHttpResult(await service.ListAsync(ReadUserId(http), ct));

    private static async Task<IResult> TrainingPlanDetailsAsync(Guid assignmentId, HttpContext http,
        MemberTrainingPlanService service, CancellationToken ct) =>
        ToHttpResult(await service.GetDetailsAsync(ReadUserId(http), assignmentId, ct));

    private static IResult ToHttpResult<T>(MemberPlanReadResult<T> result) => result.Status switch
    {
        MemberPlanReadStatus.Found => Results.Ok(result.Value),
        MemberPlanReadStatus.Invalid => Results.BadRequest(new { result.Error }),
        MemberPlanReadStatus.Missing => Results.NotFound(new { result.Error }),
        _ => throw new InvalidOperationException("Unexpected training plan read outcome.")
    };

    private static async Task<IResult> CreateAsync(CreateWorkoutPlanRequest request, HttpContext http,
        MemberTrainingPlanService service, CancellationToken ct)
    {
        if (!PhotoUpload.TryNormalize(request.CoverPhoto, out var photo)) return Results.BadRequest(new { Error = PhotoUpload.Invalid });
        request.CoverPhoto = photo;
        return ToHttpResult(await service.CreateAsync(ReadUserId(http), request, ct));
    }

    private static async Task<IResult> SelectAsync(Guid planId, SelectMemberPlanRequest request, HttpContext http,
        MemberTrainingPlanService service, CancellationToken ct) =>
        ToHttpResult(await service.SelectAsync(ReadUserId(http), planId, request, ct));

    private static Guid? ReadUserId(HttpContext http) =>
        Guid.TryParse(http.User.FindFirstValue("sub"), out var id) ? id : null;

    private static IResult ToHttpResult(MemberPlanWriteResult result) => result.Status switch
    {
        MemberPlanWriteStatus.Created => Results.Json(new { Id = result.PlanId }, statusCode: StatusCodes.Status201Created),
        MemberPlanWriteStatus.Saved => Results.NoContent(),
        MemberPlanWriteStatus.Invalid => Results.BadRequest(new { result.Error }),
        MemberPlanWriteStatus.Missing => Results.NotFound(new { result.Error }),
        MemberPlanWriteStatus.Conflict => Results.Conflict(new { result.Error }),
        MemberPlanWriteStatus.AdultRequired => MemberPlanningEligibilityHttpResult.AdultRequired(),
        _ => throw new InvalidOperationException("Unexpected training plan outcome.")
    };
}
