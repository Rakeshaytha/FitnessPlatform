namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record CorrectCompletedSetDurationRequest(int DurationSeconds, string RowVersion);
