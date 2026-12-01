using FitnessPlatform.Application.DietPlanning;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class DietPlanStore(FitnessPlatformDbContext db) : IDietPlanStore
{
    private static IQueryable<MealTemplateOption> ToOptions(IQueryable<MealTemplate> query) =>
        query.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new MealTemplateOption(item.Id, item.Name, item.DietType, item.Cuisine, item.Schedule, item.Published) { DailyCalories = item.DailyCalories });

    public Task<List<MealTemplateOption>> ListAsync(CancellationToken ct) =>
        ToOptions(db.Set<MealTemplate>().AsNoTracking()).ToListAsync(ct);

    public Task<List<MealTemplateOption>> FindPublishedAsync(string dietType, string cuisine, CancellationToken ct) =>
        ToOptions(db.Set<MealTemplate>().AsNoTracking().Where(item => item.Published &&
            item.DietType.ToUpper() == dietType && item.Cuisine.ToUpper() == cuisine)).ToListAsync(ct);

    public async Task<MealTemplate?> FindAsync(Guid id, CancellationToken ct) => await db.Set<MealTemplate>().FindAsync([id], ct);

    public async Task SaveAsync(MealTemplate template, bool isNew, CancellationToken ct)
    {
        if (isNew) db.Add(template);
        await db.SaveChangesAsync(ct);
    }
}
