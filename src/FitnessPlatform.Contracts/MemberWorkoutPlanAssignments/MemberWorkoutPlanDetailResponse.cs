using System;
using System.Collections.Generic;
using System.Text;

using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;

public sealed class MemberWorkoutPlanDetailResponse
{
    public MemberActiveWorkoutPlanResponse Assignment { get; set; }
        = new();

    public string? NutritionGoal { get; set; }
    public string? DietType { get; set; }
    public string? Cuisine { get; set; }

    public List<WorkoutPlanDayDetailResponse> Days { get; set; }
        = new();
    public string? MealPlanName { get; set; }
    public string? MealSchedule { get; set; }
}
