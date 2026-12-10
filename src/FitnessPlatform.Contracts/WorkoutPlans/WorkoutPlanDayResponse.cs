
namespace FitnessPlatform.Contracts.WorkoutPlans;

public class WorkoutPlanDayResponse
{
    public Guid Id { get; set; }

    public Guid WorkoutPlanId { get; set; }

    public int DayNumber { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool IsRestDay { get; set; }
    public bool AllowFreestyle { get; set; }

    public int? EstimatedDurationMinutes { get; set; }
}
