namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record MealTemplateOption(Guid Id, string Name, string DietType, string Cuisine, string Schedule, bool Published)
{
    public int? DailyCalories { get; init; }
}
public sealed record TrainerOption(Guid Id, string Name, string Specialties, string ProfileUrl, bool Available);
public sealed record PlanningExercise(Guid Id, string Name);
public sealed record MemberPlanSuggestions(string? TrainingLocation, bool ExerciseReviewNeeded, bool MealReviewNeeded,
    IReadOnlyList<PlanningExercise> Exercises, IReadOnlyList<MealTemplateOption> Meals, IReadOnlyList<TrainerOption> Trainers)
{
    public IReadOnlyList<PlanningTrainingTemplate> Templates { get; init; } = [];
    public IReadOnlyList<FitnessPlatform.Contracts.Recipes.RecipeOption> Recipes { get; init; } = [];
    public string? GymName { get; init; }
}
public sealed record PlanningTrainingTemplate(Guid Id, string Name, int DaysPerWeek, int DurationWeeks);

public sealed record MealSuggestionRequest(IReadOnlyList<string> Recipes);
