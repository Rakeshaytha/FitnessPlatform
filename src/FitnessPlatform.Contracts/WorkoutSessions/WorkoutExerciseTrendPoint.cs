namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record WorkoutExerciseTrendPoint(DateOnly Date, int? Reps, decimal? WeightKg, int? DurationSeconds, bool FromPlan)
{
    public string DisplayMeasurements => string.Join(" · ", new[]
    {
        WeightKg is decimal weight ? $"{weight:0.###} kg" : null,
        Reps is int reps ? $"{reps} reps" : null,
        DurationSeconds is int duration ? $"{duration} s" : null
    }.OfType<string>());
}
