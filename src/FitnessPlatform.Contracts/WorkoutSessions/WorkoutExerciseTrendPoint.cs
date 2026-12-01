namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record WorkoutExerciseTrendPoint(DateOnly Date, int? Reps, decimal? WeightKg, int? DurationSeconds, bool FromPlan);
