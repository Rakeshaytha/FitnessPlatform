namespace FitnessPlatform.Contracts.WorkoutPlans;

public sealed record MealTemplateOption(Guid Id, string Name, string DietType, string Cuisine, string Schedule, bool Published);
public sealed record TrainerOption(Guid Id, string Name, string Specialties, string ProfileUrl, bool Available);
public sealed record PlanningExercise(Guid Id, string Name);
public sealed record MemberPlanSuggestions(string? TrainingLocation, bool ExerciseReviewNeeded, bool MealReviewNeeded,
    IReadOnlyList<PlanningExercise> Exercises, IReadOnlyList<MealTemplateOption> Meals, IReadOnlyList<TrainerOption> Trainers);
