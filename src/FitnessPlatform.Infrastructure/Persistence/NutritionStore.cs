using FitnessPlatform.Application.Nutrition;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class NutritionStore(FitnessPlatformDbContext db) : INutritionStore
{
    public Task<List<NutritionIngredientOption>> ListAsync(string? search, int skip, int take, CancellationToken ct, bool activeOnly)
    {
        var query = db.Set<NutritionIngredient>().AsNoTracking();
        if (activeOnly) query = query.Where(item => item.IsActive);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(item => item.Name.Contains(search) || item.Code.Contains(search));
        return query.OrderBy(item => item.Name).ThenBy(item => item.Code).Skip(skip).Take(take)
            .Select(item => new NutritionIngredientOption(item.Id, item.Code, item.Name, item.EnergyKcal, item.ProteinGrams,
                item.CarbohydrateGrams, item.FatGrams, item.AllergenInformation, item.IsActive)).ToListAsync(ct);
    }

    public Task<NutritionIngredient?> FindAsync(string code, CancellationToken ct) =>
        db.Set<NutritionIngredient>().SingleOrDefaultAsync(item => item.Code == code, ct);

    public Task<List<Guid>> FindActiveIdsAsync(Guid[] ids, CancellationToken ct) =>
        db.Set<NutritionIngredient>().Where(item => item.IsActive && ids.Contains(item.Id)).Select(item => item.Id).ToListAsync(ct);

    public async Task SaveAsync(NutritionIngredient ingredient, bool isNew, CancellationToken ct)
    {
        if (isNew) db.Add(ingredient);
        await db.SaveChangesAsync(ct);
    }

    public Task<bool> MealExistsAsync(Guid mealId, CancellationToken ct) => db.Set<MealTemplate>().AnyAsync(item => item.Id == mealId, ct);

    public Task<List<MealTemplateIngredient>> ReadMealIngredientsAsync(Guid mealId, CancellationToken ct) =>
        db.Set<MealTemplateIngredient>().AsNoTracking().Where(item => item.MealTemplateId == mealId)
            .Include(item => item.Ingredient).OrderBy(item => item.Ingredient.Name).ThenBy(item => item.NutritionIngredientId).ToListAsync(ct);

    public async Task ReplaceMealIngredientsAsync(Guid mealId, List<MealIngredientPortion> portions, CancellationToken ct)
    {
        var items = db.Set<MealTemplateIngredient>();
        var existing = await items.Where(item => item.MealTemplateId == mealId).ToDictionaryAsync(item => item.NutritionIngredientId, ct);
        foreach (var portion in portions)
        {
            if (existing.Remove(portion.IngredientId, out var item))
                item.Grams = portion.Grams;
            else
                items.Add(new MealTemplateIngredient
                {
                    MealTemplateId = mealId, NutritionIngredientId = portion.IngredientId, Grams = portion.Grams
                });
        }
        items.RemoveRange(existing.Values);
        await db.SaveChangesAsync(ct);
    }
}
