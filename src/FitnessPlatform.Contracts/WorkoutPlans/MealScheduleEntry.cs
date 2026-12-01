namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record MealScheduleEntry(string Day, string Meal, string Recipe)
{
    public static IReadOnlyList<string> Days { get; } =
        Array.AsReadOnly(new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" });

    public static IReadOnlyList<string> Meals { get; } =
        Array.AsReadOnly(new[] { "Breakfast", "Lunch", "Snack", "Dinner" });

    public static IEnumerable<MealScheduleEntry> ReadSchedule(string schedule)
    {
        foreach (var line in schedule.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf(':');
            if (separator < 0) continue;
            var slot = line[..separator].Trim();
            var recipe = line[(separator + 1)..].Trim();
            if (recipe.Length == 0) continue;

            foreach (var day in Days)
            {
                if (!slot.StartsWith(day + " ", StringComparison.OrdinalIgnoreCase)) continue;
                var meal = Meals.FirstOrDefault(value => value.Equals(slot[(day.Length + 1)..].Trim(), StringComparison.OrdinalIgnoreCase));
                if (meal is not null) yield return new(day, meal, recipe);
                break;
            }
        }
    }

    public override string ToString() => $"{Day} {Meal}: {Recipe}";
}
