namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record FinishOfflineWorkoutRequest(Guid SessionId, Guid AssignmentId, Guid PlanId, int PlanVersion,
    Guid DayId, string TimeZoneId, DateTimeOffset StartedAt, DateTimeOffset FinishedAt,
    IReadOnlyList<OfflineWorkoutExerciseLog> Exercises);

public sealed record OfflineWorkoutExerciseLog(Guid PlanExerciseId, IReadOnlyList<LoggedExerciseSet> Sets);
