using FitnessPlatform.Application.Recipes;
using FitnessPlatform.Application.DietPlanning;
using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Application.WorkoutPlans;

public interface IPlanningDirectory
{
    Task<List<TrainerOption>> ListAvailableAsync(CancellationToken ct);
}

public sealed class MemberPlanRecommendationService(IMemberTrainingPlanStore memberPlans,
    ExerciseCatalogLibraryService exercises, DietPlanningService diets, IPlanningDirectory directory, TimeProvider clock, RecipeCatalog recipeCatalog)
{
    public async Task<(MemberPlanSuggestions? Suggestions, bool AdultRequired)> SuggestAsync(Guid userId, CancellationToken ct, IReadOnlyCollection<string>? recipes = null)
    {
        var profile = await memberPlans.FindProfileAsync(userId, ct);
        if (profile is null) return (null, false);
        if (!MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock)) return (null, true);

        var training = await memberPlans.GetWorkoutPreferencesAsync(profile.Id, ct);
        var diet = await memberPlans.GetDietaryPreferencesAsync(profile.Id, ct);
        var exerciseReview = !ConfirmedNone(profile.PlanningInjuries);
        var mealReview = !ConfirmedNone(profile.PlanningAllergies);
        var equipment = training?.TrainingLocation is "Gym" or "Mixed" && profile.PreferredGymEquipment is not null
            ? System.Text.Json.JsonSerializer.Deserialize<List<string>>(profile.PreferredGymEquipment)
            : null;

        var exerciseOptions = !exerciseReview && training is not null
            ? await exercises.RecommendAsync(training.ExperienceLevel, training.TrainingLocation, ct, equipment)
            : [];
        var mealOptions = !mealReview && diet is not null
            ? await diets.SuggestAsync(diet.DietType, diet.PreferredCuisine, ct, recipes)
            : [];
        var templates = !exerciseReview && training is not null
            ? await memberPlans.RecommendTemplatesAsync(training, ct, equipment)
            : [];
        var trainers = await directory.ListAvailableAsync(ct);

        return (new MemberPlanSuggestions(training?.TrainingLocation, exerciseReview, mealReview, exerciseOptions, mealOptions, trainers)
        {
            Templates = templates,
            Recipes = !mealReview && diet is not null ? await recipeCatalog.ForPreferencesAsync(diet.PreferredCuisine, diet.DietType, ct) : [],
            GymName = equipment is null ? null : profile.PreferredGymName
        }, false);
    }

    private static bool ConfirmedNone(string? value) => string.Equals(value?.Trim(), "None", StringComparison.OrdinalIgnoreCase);
}
