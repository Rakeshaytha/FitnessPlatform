namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record SchedulingPolicy(bool Enabled = false, bool AllowSuggested = true, bool AllowManual = true);
public sealed record WorkoutScheduleSetup(bool Suggested, DayOfWeek[]? TrainingDays, string? TimeZoneId);
public sealed record MoveWorkoutDay(Guid DayId, DateOnly OriginalDate, DateOnly NewDate);
public sealed record ScheduledWorkout(Guid DayId, string Name, DateOnly OriginalDate, DateOnly Date, string Status);
public sealed record WorkoutScheduleView(SchedulingPolicy Policy, DayOfWeek[] TrainingDays,
    DayOfWeek[] SuggestedDays, IReadOnlyList<ScheduledWorkout> Workouts, DateOnly Today, DateOnly EndDate);
