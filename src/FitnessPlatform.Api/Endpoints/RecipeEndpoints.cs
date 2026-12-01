using FitnessPlatform.Application.Recipes;
using FitnessPlatform.Contracts.Recipes;
using Microsoft.AspNetCore.Mvc;

namespace FitnessPlatform.Api.Endpoints;

internal static class RecipeEndpoints
{
    public static void MapRecipes(this IEndpointRouteBuilder app)
    {
        var routes = app.MapGroup("/api/v1").WithTags("Recipes");
        var admin = routes.MapGroup("/admin/recipes").RequireAuthorization(policy => policy.RequireRole("Admin"));
        routes.MapGet("/recipes", (string? cuisine, string? diet, int? page, RecipeCatalog recipes, CancellationToken ct) =>
            ReadAsync(cuisine, diet, page, true, recipes, ct)).RequireAuthorization(policy => policy.RequireRole("Admin", "Member"));
        admin.MapGet("/", (string? cuisine, string? diet, int? page, RecipeCatalog recipes, CancellationToken ct) =>
            ReadAsync(cuisine, diet, page, false, recipes, ct));
        admin.MapPost("/imports", async ([FromBody] RecipeImportBatch batch, RecipeCatalog recipes, CancellationToken ct) =>
            await recipes.ImportAsync(batch, ct) is { } imported
                ? Results.Ok(imported) : Results.BadRequest(new { Error = "Provide a source and up to 100 unique recipes with valid cuisine codes and HTTPS source links." }));
        admin.MapPost("/imports/wikibooks/{cuisine}", async (string cuisine, RecipeCatalog recipes, CancellationToken ct) =>
        {
            try
            {
                return await recipes.ImportProviderAsync(cuisine, ct) is { } imported
                    ? Results.Ok(imported) : Results.BadRequest(new { Error = "Choose a cuisine from the master." });
            }
            catch (Exception problem) when (problem is HttpRequestException or System.Text.Json.JsonException ||
                problem is OperationCanceledException && !ct.IsCancellationRequested)
            {
                return Results.Problem("Wikibooks could not be reached. Try again.", statusCode: 502);
            }
        });
        admin.MapPut("/{id:guid}/review", async (Guid id, ReviewRecipe review, RecipeCatalog recipes, CancellationToken ct) =>
        {
            var result = await recipes.ReviewAsync(id, review, ct);
            return result switch
            {
                true => Results.NoContent(),
                false => Results.NotFound(),
                null => Results.BadRequest(new { Error = "Select a diet classification before saving the review." })
            };
        });
    }

    private static async Task<IResult> ReadAsync(string? cuisine, string? diet, int? page, bool publishedOnly,
        RecipeCatalog recipes, CancellationToken ct)
    {
        var current = page ?? 1;
        if (current < 1 || current > int.MaxValue / 50)
            return Results.BadRequest(new { Error = "Invalid page number." });
        return Results.Ok(await recipes.ReadAsync(cuisine, diet, publishedOnly, current, ct));
    }
}
