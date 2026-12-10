namespace FitnessPlatform.Contracts.Exercises;

public sealed record CreateMemberExercise(string Name, string MuscleGroup, string? Equipment, string TrainingLocation,
    string ExerciseType, string? Instructions, string? ImageUrl);
public sealed record MemberExerciseCreated(Guid Id);
