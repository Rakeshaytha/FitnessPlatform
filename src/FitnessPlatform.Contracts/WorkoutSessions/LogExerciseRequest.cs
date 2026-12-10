namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record LogExerciseRequest(Guid EntryId, Guid ExerciseId, string TimeZoneId, IReadOnlyList<LoggedExerciseSet> Sets)
{
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed record LoggedExerciseSet(int? Reps = null, decimal? WeightKg = null, int? DurationSeconds = null, decimal? DistanceMeters = null)
{
    public decimal? Rpe { get; init; }
    public string? Notes { get; init; }
}
