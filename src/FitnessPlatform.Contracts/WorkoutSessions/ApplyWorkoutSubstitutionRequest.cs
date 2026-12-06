namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record WorkoutSubstitutionMaster(string? MovementPattern, IReadOnlyList<string> Equipment);

public sealed record ApplyWorkoutSubstitutionRequest(Guid ExerciseId, string RowVersion, string[] Equipment);
