namespace FitnessPlatform.Contracts.Exercises;

public static class ExerciseLoggingDefaults
{
    public static bool PrefersDuration(string name, string? exerciseType) =>
        exerciseType?.Equals("Cardio", StringComparison.OrdinalIgnoreCase) == true ||
        name.Contains("plank", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("isometric hold", StringComparison.OrdinalIgnoreCase);
}
