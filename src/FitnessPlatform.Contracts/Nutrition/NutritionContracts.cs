namespace FitnessPlatform.Contracts.Nutrition;

public sealed record NutritionIngredientOption(Guid Id, string Code, string Name, decimal? EnergyKcal,
    decimal? ProteinGrams, decimal? CarbohydrateGrams, decimal? FatGrams, string? AllergenInformation, bool IsActive);

public sealed record SaveNutritionIngredientRequest(string Name, decimal? EnergyKcal, decimal? ProteinGrams,
    decimal? CarbohydrateGrams, decimal? FatGrams, string? AllergenInformation, bool IsActive);

public sealed record MealIngredientPortion(Guid IngredientId, decimal Grams);

public sealed record SaveMealIngredientsRequest(List<MealIngredientPortion> Ingredients);

public sealed record MealNutritionResponse(IReadOnlyList<MealIngredientPortion> Ingredients,
    decimal? EnergyKcal, decimal? ProteinGrams, decimal? CarbohydrateGrams, decimal? FatGrams);
