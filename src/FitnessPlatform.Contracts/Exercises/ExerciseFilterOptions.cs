namespace FitnessPlatform.Contracts.Exercises;

public sealed record ExerciseFilterOptions(
    IReadOnlyList<string> MuscleGroups,
    IReadOnlyList<string> Equipment,
    IReadOnlyList<string> DifficultyLevels,
    IReadOnlyList<string> TrainingLocations)
{
    public IReadOnlyList<string> ExerciseTypes { get; init; } = [];
}
