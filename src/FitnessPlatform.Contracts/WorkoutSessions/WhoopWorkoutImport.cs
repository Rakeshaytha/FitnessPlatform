namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record WhoopImportStart(string Url, string State);
public sealed record WhoopImportComplete(string Code, string State);

public sealed record SyncWhoopWorkouts(string Connection);
public sealed record WhoopMobileImportResult(string? Connection, HealthWorkoutImportResult? Workouts, string? Message = null);
