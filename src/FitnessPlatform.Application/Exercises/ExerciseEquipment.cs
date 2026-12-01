namespace FitnessPlatform.Application.Exercises;

public static class ExerciseEquipment
{
    public static string[] Items(string? value) =>
        (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(item => item.Replace('_', ' '))
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static bool Fits(string? requirements, IReadOnlySet<string> confirmed)
    {
        var required = Items(requirements);
        return required.Length > 0 && required.All(item => !IsRequired(item) || confirmed.Contains(item));
    }

    public static bool IsRequired(string item) =>
        !new[] { "Bodyweight", "None", "No equipment" }.Contains(item, StringComparer.OrdinalIgnoreCase);
}
