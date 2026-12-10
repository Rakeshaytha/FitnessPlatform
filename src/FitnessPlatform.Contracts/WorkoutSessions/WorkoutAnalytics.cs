namespace FitnessPlatform.Contracts.WorkoutSessions;

public enum WorkoutAnalyticsGrouping { Overall, Plan, Exercise, MuscleGroup, Equipment, Source, BodyPart, Weekday }

public enum WorkoutAnalyticsInterval { Day, Week, Month }

public enum WorkoutAnalyticsMetric { Workouts, Sets, Reps, Volume, PeakWeight, ExerciseTime, TrainingDays, ExercisesPerformed, PeakReps, CardioMinutes }

public sealed record WorkoutAnalyticsResponse(
    DateOnly FromDate, DateOnly ToDate, WorkoutAnalyticsInterval Interval,
    WorkoutAnalyticsTotals Totals, IReadOnlyList<WorkoutAnalyticsSeries> Series)
{
    public IReadOnlyList<WorkoutAnalyticsPoint> OverallPoints { get; init; } = [];
    public IReadOnlyList<WorkoutPlanAdherence> PlanAdherence { get; init; } = [];
}

public sealed record WorkoutPlanAdherence(Guid AssignmentId, string PlanName, DateOnly StartDate, int DaysPerWeek,
    int LoggedTrainingDays, int TargetDays, int CreditedDays, int PlannedExercises, int CompletedExercises)
{
    public int? CurrentWeekTarget { get; init; }
    public int CurrentWeekCompleted { get; init; }

    public int? TargetPercent => TargetDays == 0 ? null : (int)Math.Round(100m * CreditedDays / TargetDays);
}

public sealed record WorkoutAnalyticsSeries(string Key, string Label, WorkoutAnalyticsTotals Totals,
    IReadOnlyList<WorkoutAnalyticsPoint> Points);

public sealed record WorkoutAnalyticsPoint(DateOnly PeriodStart, WorkoutAnalyticsTotals Totals);

public sealed record WorkoutAnalyticsTotals(int Workouts, int Sets, long? Reps, decimal? VolumeKg,
    decimal? PeakWeightKg, long? ExerciseSeconds)
{
    public long CardioSeconds { get; init; }
    public int TrainingDays { get; init; }
    public int ExercisesPerformed { get; init; }
    public int? PeakReps { get; init; }

    public decimal? Value(WorkoutAnalyticsMetric metric) => metric switch
    {
        WorkoutAnalyticsMetric.Workouts => Workouts,
        WorkoutAnalyticsMetric.TrainingDays => TrainingDays,
        WorkoutAnalyticsMetric.ExercisesPerformed => ExercisesPerformed,
        WorkoutAnalyticsMetric.PeakReps => PeakReps,
        WorkoutAnalyticsMetric.Sets => Sets,
        WorkoutAnalyticsMetric.Reps => Reps,
        WorkoutAnalyticsMetric.Volume => VolumeKg,
        WorkoutAnalyticsMetric.PeakWeight => PeakWeightKg,
        WorkoutAnalyticsMetric.ExerciseTime => ExerciseSeconds,
        WorkoutAnalyticsMetric.CardioMinutes => CardioSeconds / 60m,
        _ => null
    };
}
