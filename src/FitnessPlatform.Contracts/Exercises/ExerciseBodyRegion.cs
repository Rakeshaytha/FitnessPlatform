namespace FitnessPlatform.Contracts.Exercises;

public static class ExerciseBodyRegion
{
    private static readonly Dictionary<string, string[]> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Chest"] = ["chest", "pectorals", "pecs"],
        ["Back"] = ["back", "upper back", "middle back", "lower back", "lats", "latissimus dorsi", "traps", "trapezius", "rhomboids"],
        ["Shoulders"] = ["shoulder", "shoulders", "delts", "deltoids"],
        ["Arms"] = ["arms", "biceps", "triceps", "forearms"],
        ["Core"] = ["core", "abdominals", "abs", "obliques"],
        ["Lower body"] = ["legs", "quadriceps", "quads", "hamstrings", "calves", "glutes", "adductors", "abductors", "hip flexors", "hips"],
        ["Full body"] = ["full body", "full-body"]
    };

    public static IReadOnlyCollection<string> Names => Groups.Keys;

    public static string[] MuscleGroups(string? region) =>
        region is not null && Groups.TryGetValue(region.Trim(), out var values) ? values.ToArray() : [];

    public static bool IsUpperBodyCategory(string category)
    {
        var label = category.Trim().Replace('-', ' ').Replace('–', ' ').Replace('—', ' ').Replace(':', ' ');
        return label.Equals("Upper Body", StringComparison.OrdinalIgnoreCase) ||
            label.StartsWith("Upper Body ", StringComparison.OrdinalIgnoreCase) ||
            label.Equals("Core & Back", StringComparison.OrdinalIgnoreCase) ||
            FromMuscleGroup(category) is "Chest" or "Back" or "Shoulders" or "Arms";
    }

    public static string FromMuscleGroup(string? muscleGroup)
    {
        foreach (var region in Groups)
            if (region.Value.Contains(muscleGroup?.Trim(), StringComparer.OrdinalIgnoreCase))
                return region.Key;

        return "Other or unspecified";
    }
}
