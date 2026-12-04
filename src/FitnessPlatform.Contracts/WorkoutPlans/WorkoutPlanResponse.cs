
namespace FitnessPlatform.Contracts.WorkoutPlans;

public class WorkoutPlanResponse
{
    public string? CoverPhoto { get; set; }
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string GoalCode { get; set; } = string.Empty;

    public string ExperienceLevel { get; set; } = string.Empty;

    public string TrainingLocation { get; set; } = string.Empty;

    public int DaysPerWeek { get; set; }

    public int DurationWeeks { get; set; }

    public bool IsActive { get; set; }

    public string ReviewStatus { get; set; } = string.Empty;

    public string? RejectionReason { get; set; }

    public string? ReviewComment { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
    public string? NutritionGoal { get; set; }
    public string? DietType { get; set; }
    public string? Cuisine { get; set; }

}
