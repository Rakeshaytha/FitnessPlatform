using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.DietPlanning;

public interface IDietPlanStore
{
    Task<List<MealTemplateOption>> ListAsync(CancellationToken ct);
    Task<List<MealTemplateOption>> FindPublishedAsync(string dietType, string cuisine, CancellationToken ct);
    Task<MealTemplate?> FindAsync(Guid id, CancellationToken ct);
    Task SaveAsync(MealTemplate template, bool isNew, CancellationToken ct);
}

public sealed class DietPlanningService(IDietPlanStore store)
{
    public Task<List<MealTemplateOption>> ListAsync(CancellationToken ct) => store.ListAsync(ct);

    public async Task<List<MealTemplateOption>> SuggestAsync(string dietType, string cuisine, CancellationToken ct,
        IReadOnlyCollection<string>? preferredRecipes = null)
    {
        var matching = await store.FindPublishedAsync(dietType.ToUpperInvariant(), cuisine.ToUpperInvariant(), ct);
        if (preferredRecipes is null || preferredRecipes.Count == 0) return matching.Take(12).ToList();

        var preferred = preferredRecipes.Select(recipe => recipe.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return matching.Select(template => new
            {
                Template = template,
                Matches = MealScheduleEntry.ReadSchedule(template.Schedule)
                    .Select(entry => entry.Recipe).Distinct(StringComparer.OrdinalIgnoreCase).Count(preferred.Contains)
            })
            .Where(result => result.Matches > 0)
            .OrderByDescending(result => result.Matches)
            .Take(12).Select(result => result.Template).ToList();
    }

    public async Task<MealTemplateOption?> ResolvePublishedAsync(Guid id, string dietType, string cuisine, CancellationToken ct)
    {
        var template = await store.FindAsync(id, ct);
        if (template is not { Published: true } ||
            !string.Equals(template.DietType, dietType, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(template.Cuisine, cuisine, StringComparison.OrdinalIgnoreCase)) return null;

        return new(template.Id, template.Name, template.DietType, template.Cuisine, template.Schedule, template.Published);
    }

    public async Task<(bool Found, string? Error)> SaveAsync(MealTemplateOption input, CancellationToken ct)
    {
        if (!Valid(input.Name, 150) || !Valid(input.DietType, 50) || !Valid(input.Cuisine, 50) || !Valid(input.Schedule, 4000) || input.DailyCalories is <= 0 or > 20000)
            return (false, "Provide a name, diet type, cuisine and meal schedule within the field limits.");

        var isNew = input.Id == Guid.Empty;
        var item = isNew ? new MealTemplate() : await store.FindAsync(input.Id, ct);
        if (item is null) return (false, null);

        item.Name = input.Name.Trim();
        item.DietType = input.DietType.Trim();
        item.Cuisine = input.Cuisine.Trim();
        item.Schedule = input.Schedule.Trim();
        item.Published = input.Published;
        item.DailyCalories = input.DailyCalories;
        await store.SaveAsync(item, isNew, ct);
        return (true, null);
    }

    private static bool Valid(string? value, int max) => value?.Trim() is { Length: > 0 } text && text.Length <= max;
}
