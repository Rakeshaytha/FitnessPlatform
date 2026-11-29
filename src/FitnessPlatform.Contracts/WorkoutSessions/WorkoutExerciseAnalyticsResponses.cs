namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record WorkoutPersonalRecordExerciseResponse(Guid ExerciseId, string ExerciseName);

public sealed record WorkoutExercisePersonalRecordsResponse(
    Guid ExerciseId,
    decimal? MaxWeightKg,
    int? MaxReps,
    int? MaxDurationSeconds,
    decimal? MaxDistanceMeters,
    decimal? MaxSetVolumeKg);

public sealed record WorkoutExerciseProgressionResponse(
    Guid ExerciseId,
    Guid WorkoutSessionId,
    int PlannedSets,
    int PlannedReps,
    int RecordedWorkingSets,
    decimal BaselineWeightKg,
    string Recommendation);
