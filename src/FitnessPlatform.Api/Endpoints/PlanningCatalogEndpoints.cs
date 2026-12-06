using FitnessPlatform.Contracts;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Application.DietPlanning;
using System.Security.Claims;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Api.Endpoints;

internal static class PlanningCatalogEndpoints
{
    public static void MapPlanningCatalog(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/planning-catalog").RequireAuthorization(p => p.RequireRole("Admin"));
        admin.MapGet("/meals", async (DietPlanningService diets, CancellationToken ct) =>
            Results.Ok(await diets.ListAsync(ct)));
        admin.MapGet("/trainers", async (TrainerCatalog trainers, CancellationToken ct) => Results.Ok(await trainers.ListAllAsync(ct)));
        admin.MapPut("/meals", SaveMealAsync);
        admin.MapPut("/trainers", SaveTrainerAsync);

        app.MapGet("/api/v1/trainers", (string? search, int? page, TrainerCatalog trainers, CancellationToken ct) =>
            ReadTrainersAsync(search, page, true, trainers, ct)).RequireAuthorization(policy => policy.RequireRole("Admin", "Member"));
        app.MapPost("/api/member/trainer-plan-requests/{trainerId:guid}", TrainerPlanRequests.SendAsync)
            .RequireAuthorization(p => p.RequireRole("Member"))
            .RequireRateLimiting(TrainerPlanRequests.RateLimitPolicy).AddEndpointFilter<MarketPlanningFilter>();
        var directory = app.MapGroup("/api/v1/admin/trainers").RequireAuthorization(policy => policy.RequireRole("Admin"));
        directory.MapGet("/", (string? search, int? page, TrainerCatalog trainers, CancellationToken ct) =>
            ReadTrainersAsync(search, page, false, trainers, ct));
        directory.MapPost("/imports", async (MasterImportBatch<ImportTrainer> batch, TrainerCatalog trainers, CancellationToken ct) =>
            await trainers.ImportAsync(batch, ct) is { } imported ? Results.Ok(imported) :
                Results.BadRequest(new { Error = "Provide a source and up to 100 valid trainer listings with unique external IDs." }))
            .AddEndpointFilter<SerializableTransactionFilter>();
        directory.MapPut("/", SaveTrainerAsync);

        app.MapGet("/api/member/planning-suggestions", (HttpContext http, MemberPlanRecommendationService recommendations, CancellationToken ct) =>
            SuggestAsync(http, recommendations, ct)).RequireAuthorization(p => p.RequireRole("Member")).AddEndpointFilter<MarketPlanningFilter>();
        app.MapPost("/api/member/planning-suggestions/meals", (MealSuggestionRequest input, HttpContext http,
            MemberPlanRecommendationService recommendations, CancellationToken ct) =>
        {
            if (input.Recipes is null || input.Recipes.Count > 28 ||
                input.Recipes.Any(recipe => string.IsNullOrWhiteSpace(recipe) || recipe.Length > 200))
                return Task.FromResult(Results.BadRequest(new { Error = "Provide up to 28 recipe names of up to 200 characters each." }));
            return SuggestAsync(http, recommendations, ct, input.Recipes);
        }).RequireAuthorization(p => p.RequireRole("Member")).AddEndpointFilter<MarketPlanningFilter>();
    }

    private static async Task<IResult> ReadTrainersAsync(string? search, int? page, bool availableOnly, TrainerCatalog trainers, CancellationToken ct)
    {
        var number = page ?? 1;
        if (number < 1 || number > int.MaxValue / 50) return Results.BadRequest(new { Error = "Invalid page number." });
        return Results.Ok(await trainers.ReadAsync(search, availableOnly, number, ct));
    }

    private static async Task<IResult> SaveMealAsync(MealTemplateOption input, DietPlanningService diets, CancellationToken ct)
    {
        var result = await diets.SaveAsync(input, ct);
        if (result.Error is not null) return Results.BadRequest(new { result.Error });
        return result.Found ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> SaveTrainerAsync(TrainerOption input, TrainerCatalog trainers, CancellationToken ct) =>
        (await trainers.SaveAsync(input, ct)) switch
        {
            true => Results.NoContent(),
            false => Results.NotFound(),
            null => Results.BadRequest(new { Error = TrainerCatalog.InvalidTrainer })
        };

    private static async Task<IResult> SuggestAsync(HttpContext http, MemberPlanRecommendationService recommendations, CancellationToken ct, IReadOnlyCollection<string>? recipes = null)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
        var result = await recommendations.SuggestAsync(userId, ct, recipes);
        if (result.AdultRequired) return MemberPlanningEligibilityHttpResult.AdultRequired();
        return result.Suggestions is null ? Results.NotFound() : Results.Ok(result.Suggestions);
    }
}
