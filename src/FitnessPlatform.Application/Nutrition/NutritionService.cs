using FitnessPlatform.Contracts;
using FitnessPlatform.Application.MasterData;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.Nutrition;

public interface INutritionStore
{
    Task<List<NutritionIngredientOption>> ListAsync(string? search, int skip, int take, CancellationToken ct, bool activeOnly);
    Task<NutritionIngredient?> FindAsync(string code, CancellationToken ct);
    Task<List<Guid>> FindActiveIdsAsync(Guid[] ids, CancellationToken ct);
    Task SaveAsync(NutritionIngredient ingredient, bool isNew, CancellationToken ct);
    Task<bool> MealExistsAsync(Guid mealId, CancellationToken ct);
    Task<List<MealTemplateIngredient>> ReadMealIngredientsAsync(Guid mealId, CancellationToken ct);
    Task ReplaceMealIngredientsAsync(Guid mealId, List<MealIngredientPortion> portions, CancellationToken ct);
}

public sealed class NutritionService(INutritionStore store)
{
    public Task<List<NutritionIngredientOption>> ListAsync(string? search, int page, CancellationToken ct, bool activeOnly = false) =>
        store.ListAsync(search?.Trim(), (page - 1) * 50, 50, ct, activeOnly);

    public async Task<MasterImportResult?> ImportAsync(MasterImportBatch<SaveNutritionIngredientRequest> batch, CancellationToken ct)
    {
        if (!MasterImportIdentity.IsValid(batch)) return null;
        var added = 0;
        foreach (var item in batch.Items)
        {
            var code = $"EXT-{MasterImportIdentity.Create(batch.Source, item.ExternalId):N}".ToUpperInvariant();
            if (await store.FindAsync(code, ct) is not null) continue;
            if (await SaveAsync(code, item.Value with { IsActive = false }, ct) is not null) return null;
            added++;
        }
        return new(added, batch.Items.Count - added);
    }

    public async Task<string?> SaveAsync(string code, SaveNutritionIngredientRequest input, CancellationToken ct)
    {
        var normalizedCode = code.Trim().ToUpperInvariant();
        var name = input.Name?.Trim();
        if (normalizedCode.Length is < 1 or > 50 || normalizedCode.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) ||
            name is not { Length: > 0 and <= 150 } || input.AllergenInformation?.Trim().Length > 1000 ||
            input.EnergyKcal is < 0 or > 1000 || input.ProteinGrams is < 0 or > 100 ||
            input.CarbohydrateGrams is < 0 or > 100 || input.FatGrams is < 0 or > 100 ||
            (input.ProteinGrams ?? 0) + (input.CarbohydrateGrams ?? 0) + (input.FatGrams ?? 0) > 100)
            return "Provide a valid ingredient code, name, and nutrition values per 100 g.";

        var ingredient = await store.FindAsync(normalizedCode, ct);
        var isNew = ingredient is null;
        ingredient ??= new NutritionIngredient { Code = normalizedCode };
        ingredient.Name = name;
        ingredient.EnergyKcal = input.EnergyKcal;
        ingredient.ProteinGrams = input.ProteinGrams;
        ingredient.CarbohydrateGrams = input.CarbohydrateGrams;
        ingredient.FatGrams = input.FatGrams;
        ingredient.AllergenInformation = string.IsNullOrWhiteSpace(input.AllergenInformation) ? null : input.AllergenInformation.Trim();
        ingredient.IsActive = input.IsActive;
        await store.SaveAsync(ingredient, isNew, ct);
        return null;
    }

    public async Task<MealNutritionResponse?> GetMealNutritionAsync(Guid mealId, CancellationToken ct)
    {
        if (!await store.MealExistsAsync(mealId, ct)) return null;
        var rows = await store.ReadMealIngredientsAsync(mealId, ct);
        decimal? Total(Func<NutritionIngredient, decimal?> get) =>
            rows.Count > 0 && rows.All(row => get(row.Ingredient).HasValue)
                ? Math.Round(rows.Sum(row => get(row.Ingredient)!.Value * row.Grams / 100), 2)
                : null;
        return new(rows.Select(row => new MealIngredientPortion(row.NutritionIngredientId, row.Grams)).ToList(),
            Total(item => item.EnergyKcal), Total(item => item.ProteinGrams),
            Total(item => item.CarbohydrateGrams), Total(item => item.FatGrams));
    }

    public async Task<(bool Found, string? Error)> SaveMealIngredientsAsync(Guid mealId, SaveMealIngredientsRequest request, CancellationToken ct)
    {
        var portions = request.Ingredients;
        if (portions is null || portions.Count > 100 ||
            portions.Any(item => item is null || item.IngredientId == Guid.Empty || item.Grams is < 0.01m or > 100000m) ||
            portions.Select(item => item.IngredientId).Distinct().Count() != portions.Count)
            return (false, "Provide up to 100 distinct ingredients with quantities in grams.");

        if (!await store.MealExistsAsync(mealId, ct)) return (false, null);
        var ids = portions.Select(item => item.IngredientId).ToArray();
        if ((await store.FindActiveIdsAsync(ids, ct)).Count != ids.Length)
            return (false, "Select active ingredients from the Nutrition master.");

        await store.ReplaceMealIngredientsAsync(mealId, portions, ct);
        return (true, null);
    }
}
