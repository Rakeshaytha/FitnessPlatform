namespace FitnessPlatform.Contracts.Exercises;

public sealed record ExerciseGroupTile(string Name, string? ImageUrl)
{
    public int? ExerciseCount { get; init; }
}
