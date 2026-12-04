namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record MemberPlanOption(Guid Id, string Name, string Description, int DaysPerWeek, int DurationWeeks,
    bool IsPersonal, string? NutritionGoal, string? DietType, string? Cuisine, bool MatchesFoodPreferences, bool IsSaved = false)
{
    public string? CoverPhoto { get; init; }
    public string TrainingLocation { get; init; } = "";
}

public sealed record SelectMemberPlanRequest(DateOnly StartDate);

public sealed record MemberTrainingPlan(Guid AssignmentId, Guid WorkoutPlanId, string Name, DateOnly StartDate, string Status)
{
    public string? ThumbnailUrl { get; init; }
}
