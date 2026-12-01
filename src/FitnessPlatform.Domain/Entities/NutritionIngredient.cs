namespace FitnessPlatform.Domain.Entities;

public sealed class NutritionIngredient
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal? EnergyKcal { get; set; }
    public decimal? ProteinGrams { get; set; }
    public decimal? CarbohydrateGrams { get; set; }
    public decimal? FatGrams { get; set; }
    public string? AllergenInformation { get; set; }
    public bool IsActive { get; set; }
}

public sealed class MealTemplateIngredient
{
    public Guid MealTemplateId { get; set; }
    public Guid NutritionIngredientId { get; set; }
    public NutritionIngredient Ingredient { get; set; } = null!;
    public decimal Grams { get; set; }
}
