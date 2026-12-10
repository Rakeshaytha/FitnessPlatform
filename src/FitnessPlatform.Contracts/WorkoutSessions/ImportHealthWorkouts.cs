namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record ImportHealthWorkout(string Activity, DateTimeOffset Start, DateTimeOffset End,
    string? ProviderId = null, decimal? DistanceMeters = null);
public sealed record ImportHealthWorkoutsRequest(IReadOnlyList<ImportHealthWorkout> Workouts);
public sealed record HealthWorkoutImportResult(int Imported, int AlreadyRecorded);

public sealed record SyncedWorkoutOption(Guid Id, string Source, string Activity, DateTime StartedAtUtc,
    int DurationSeconds, decimal? DistanceMeters);

public sealed record UseSyncedWorkoutRequest(Guid ImportedWorkoutId, string RowVersion);
