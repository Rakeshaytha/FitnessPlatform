namespace FitnessPlatform.Domain.Entities;

public class WorkoutPlan
{
    public string? CoverPhoto { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string GoalCode { get; set; } = string.Empty;

    public string ExperienceLevel { get; set; } = string.Empty;

    public string TrainingLocation { get; set; } = string.Empty;

    public int DaysPerWeek { get; set; }

    public int DurationWeeks { get; set; }

    public bool IsActive { get; set; } = true;

    public string ReviewStatus { get; set; } = "Draft";

    public string? RejectionReason { get; set; }

    public string? ReviewComment { get; set; }

    // Workout Plan Versioning

    public int VersionNumber { get; set; } = 1;

    public Guid VersionGroupId { get; set; }

    public Guid? PreviousVersionId { get; set; }

    public bool IsLatestVersion { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public string? NutritionGoal { get; set; }
    public string? DietType { get; set; }
    public string? Cuisine { get; set; }
    public Guid? OwnerProfileId { get; set; }

    public string? MealPlanName { get; set; }
    public string? MealSchedule { get; set; }
}