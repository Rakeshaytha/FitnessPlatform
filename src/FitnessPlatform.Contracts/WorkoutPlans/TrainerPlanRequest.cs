namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record TrainerPlanRequest(string Goal, int TrainingDays, string Location, string? Equipment,
    bool ShareProfile);
