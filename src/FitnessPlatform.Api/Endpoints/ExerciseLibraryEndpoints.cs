using FitnessPlatform.Application.Exercises;
using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Api.Endpoints;

public static class ExerciseLibraryEndpoints
{
    public static IEndpointRouteBuilder MapExerciseLibraryEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/exercise-library")
            .WithTags("Exercise Library")
            .RequireAuthorization();

        group.MapPost("/custom", async (CreateMemberExercise request, ClaimsPrincipal principal,
            MemberExerciseCreator creator, CancellationToken ct) =>
        {
            if (GetUserId(principal) is not Guid userId) return Results.Unauthorized();
            if (!PhotoUpload.TryNormalize(request.ImageUrl, out var photo)) return Results.BadRequest(new { Error = PhotoUpload.Invalid });
            var result = await creator.CreateAsync(userId, request with { ImageUrl = photo }, ct);
            return result.Error is { } error
                ? Results.BadRequest(new { Error = error })
                : Results.Created($"/api/exercise-library/{result.Id}", new MemberExerciseCreated(result.Id));
        }).RequireAuthorization(policy => policy.RequireRole("Member"))
          .WithName("CreateMemberExercise").Produces<MemberExerciseCreated>(201);

        group.MapPut("/{id:guid}/favourite", AddFavouriteAsync)
            .RequireAuthorization(policy => policy.RequireRole("Member"))
            .AddEndpointFilter<SerializableTransactionFilter>();
        group.MapDelete("/{id:guid}/favourite", RemoveFavouriteAsync)
            .RequireAuthorization(policy => policy.RequireRole("Member"));

        group.MapGet("/groups", async (ClaimsPrincipal principal, ExerciseCatalogLibraryService catalog, CancellationToken ct) =>
            Results.Ok(await catalog.GetGroupTilesAsync(GetUserId(principal), ct)))
            .AddEndpointFilter<ExerciseMarketCatalogFilter>().WithName("GetExerciseGroups").Produces<List<ExerciseGroupTile>>();

        group.MapGet("/filter-options", async (ExerciseCatalogLibraryService catalog, CancellationToken cancellationToken) =>
            Results.Ok(await catalog.FilterOptionsAsync(cancellationToken))).AddEndpointFilter<ExerciseMarketCatalogFilter>();

        group.MapGet("/", async (
            string? search,
            string? muscleGroup,
            string? supportingMuscle,
            string? bodyPart,
            string? exerciseType,
            string? equipment,
            string? difficultyLevel,
            string? trainingLocation,
            bool? favouritesOnly,
            bool? favouritesFirst,
            bool? wearableOnly,
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            bool? includePageInfo,
            ExerciseCatalogLibraryService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.SearchAsync(search, muscleGroup, exerciseType, equipment, difficultyLevel, trainingLocation, favouritesOnly, favouritesFirst, GetUserId(principal), page, pageSize, cancellationToken, bodyPart, wearableOnly == true, supportingMuscle, includePageInfo == true)).ToHttpResult())
        .AddEndpointFilter<ExerciseMarketCatalogFilter>().WithName("GetExerciseLibrary");

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            ExerciseCatalogLibraryService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.GetAsync(id, GetUserId(principal), cancellationToken)).ToHttpResult())
        .AddEndpointFilter<ExerciseMarketCatalogFilter>().WithName("GetExerciseLibraryById");

        return app;
    }

    private static Guid? GetUserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out var id) ? id : null;

    private static async Task<IResult> AddFavouriteAsync(Guid id, ClaimsPrincipal principal,
        ExerciseCatalogLibraryService catalog, CancellationToken cancellationToken) =>
        (await catalog.AddFavouriteAsync(id, GetUserId(principal), cancellationToken)).ToHttpResult();

    private static async Task<IResult> RemoveFavouriteAsync(Guid id, ClaimsPrincipal principal,
        ExerciseCatalogLibraryService catalog, CancellationToken cancellationToken) =>
        (await catalog.RemoveFavouriteAsync(id, GetUserId(principal), cancellationToken)).ToHttpResult();
}
