using FitnessPlatform.Contracts;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.Nutrition;
using FitnessPlatform.Contracts.Nutrition;

namespace FitnessPlatform.Api.Endpoints;

internal static class NutritionEndpoints
{
    public static void MapNutrition(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/nutrition").WithTags("Nutrition")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));
        app.MapGet("/api/v1/nutrition/ingredients", async (string? search, int? page, NutritionService service, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number < 1 || number > int.MaxValue / 50) return Results.BadRequest(new { Error = "Invalid page number." });
            return Results.Ok(await service.ListAsync(search, number, ct, activeOnly: true));
        }).RequireAuthorization(policy => policy.RequireRole("Admin", "Member"));
        group.MapPost("/ingredients/imports", async (MasterImportBatch<SaveNutritionIngredientRequest> batch, NutritionService service, CancellationToken ct) =>
            await service.ImportAsync(batch, ct) is { } imported ? Results.Ok(imported) :
                Results.BadRequest(new { Error = "Provide a source and up to 100 unique ingredient records with valid nutrient values." }))
            .AddEndpointFilter<SerializableTransactionFilter>();
        group.MapGet("/ingredients", async (string? search, int? page, NutritionService service, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number < 1 || number > int.MaxValue / 50) return Results.BadRequest(new { Error = "Invalid page number." });
            return Results.Ok(await service.ListAsync(search, number, ct));
        });
        group.MapPut("/ingredients/{code}", async (string code, SaveNutritionIngredientRequest input,
            NutritionService service, CancellationToken ct) =>
        {
            var error = await service.SaveAsync(code, input, ct);
            return error is null ? Results.NoContent() : Results.BadRequest(new { Error = error });
        }).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapGet("/meals/{mealId:guid}/ingredients", async (Guid mealId, NutritionService service, CancellationToken ct) =>
        {
            var result = await service.GetMealNutritionAsync(mealId, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });
        group.MapPut("/meals/{mealId:guid}/ingredients", async (Guid mealId, SaveMealIngredientsRequest input,
            NutritionService service, CancellationToken ct) =>
        {
            var result = await service.SaveMealIngredientsAsync(mealId, input, ct);
            if (result.Error is not null) return Results.BadRequest(new { result.Error });
            return result.Found ? Results.NoContent() : Results.NotFound();
        }).AddEndpointFilter<SerializableTransactionFilter>();
    }
}
