namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record MemberPlanOption(Guid Id, string Name, string Description, int DaysPerWeek, int DurationWeeks,
    bool IsPersonal, string? NutritionGoal, string? DietType, string? Cuisine, bool MatchesFoodPreferences, bool IsSaved = false)
{
    public string? CoverPhoto { get; init; }
    public string TrainingLocation { get; init; } = "";
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed record MemberPlanCategory(string Name, string? CoverPhoto, string? TrainingLocation = null, string? WorkoutType = null)
{
    public int PlanCount { get; init; }
}

public sealed record SelectMemberPlanRequest(DateOnly StartDate);

public sealed record MemberTrainingPlan(Guid AssignmentId, Guid WorkoutPlanId, string Name, DateOnly StartDate, string Status)
{
    public string? ThumbnailUrl { get; init; }
    public int DaysPerWeek { get; init; }
    public int DurationWeeks { get; init; }
    public string? TrainingLocation { get; init; }
    public int CompletedTrainingDays { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
}
