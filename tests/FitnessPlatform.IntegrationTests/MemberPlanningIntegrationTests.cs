using FitnessPlatform.Contracts;
using FitnessPlatform.Application.WorkoutPlans;
using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.DietaryPreferences;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.Recipes;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class MemberPlanningIntegrationTests
{
    [Fact]
    public async Task PlanningUsesMemberPreferencesAndKeepsHealthNotesPrivate()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var administrator = await WorkoutSessionTestData.CreateAdminAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(admin, administrator.Email);

        const string intake = "/api/member/planning-intake";
        const string suggestions = "/api/member/planning-suggestions";
        using var forbidden = await admin.GetAsync(intake);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var diet = await member.PutAsJsonAsync($"/api/profiles/{fixture.Member.ProfileId}/dietary-preferences",
            new SaveDietaryPreferenceRequest { DietType = "Vegetarian", PreferredCuisine = "Indian" });
        diet.EnsureSuccessStatusCode();
        using var intakeSaved = await member.PutAsJsonAsync(intake, new MemberPlanningIntake("None", "None", null));
        intakeSaved.EnsureSuccessStatusCode();
        using var gym = await member.PutAsJsonAsync("/api/member/gyms/preferred", new SaveGymRequest("Member gym"));
        gym.EnsureSuccessStatusCode();
        Assert.Equal("Member gym", (await member.GetFromJsonAsync<MemberPlanningIntake>(intake))?.GymName);

        var id = Guid.NewGuid().ToString("N");
        var mealName = "Meal " + id;
        var recipeName = "Vegetable poha " + id;
        var schedule = "Monday breakfast: " + recipeName;
        using var meal = await admin.PutAsJsonAsync("/api/admin/planning-catalog/meals",
            new MealTemplateOption(Guid.Empty, mealName, "Vegetarian", "Indian", schedule, true));
        meal.EnsureSuccessStatusCode();
        var trainerName = "Trainer " + id;
        using var trainer = await admin.PutAsJsonAsync("/api/admin/planning-catalog/trainers",
            new TrainerOption(Guid.Empty, trainerName, "Workout planning", "https://example.com/trainer", true));
        trainer.EnsureSuccessStatusCode();

        var results = await member.GetFromJsonAsync<MemberPlanSuggestions>(suggestions);
        Assert.NotNull(results);
        Assert.False(results.ExerciseReviewNeeded);
        Assert.False(results.MealReviewNeeded);
        var templates = await admin.GetFromJsonAsync<List<MealTemplateOption>>("/api/admin/planning-catalog/meals");
        var chosen = Assert.Single(templates!, item => item.Name == mealName);
        Assert.Contains(results.Meals, item => item.DietType == "Vegetarian" && item.Cuisine == "Indian");

        const string recipeApi = "/api/v1/admin/recipes";
        var source = "test-" + id;
        var batch = new RecipeImportBatch(source, [new("1", "Test rice " + id, "indian", "https://example.com/rice")]);
        using var imported = await admin.PostAsJsonAsync(recipeApi + "/imports", batch);
        imported.EnsureSuccessStatusCode();
        Assert.Equal(new RecipeImportResult(1, 0), await imported.Content.ReadFromJsonAsync<RecipeImportResult>());
        using var repeated = await admin.PostAsJsonAsync(recipeApi + "/imports", batch);
        repeated.EnsureSuccessStatusCode();
        Assert.Equal(new RecipeImportResult(0, 1), await repeated.Content.ReadFromJsonAsync<RecipeImportResult>());
        var drafts = await admin.GetFromJsonAsync<List<RecipeOption>>(recipeApi + "?cuisine=indian");
        var recipe = Assert.Single(drafts!, item => item.Source == source);
        Assert.False(recipe.Published);
        var publicRecipes = await member.GetFromJsonAsync<List<RecipeOption>>("/api/v1/recipes?cuisine=indian&diet=vegetarian");
        Assert.DoesNotContain(publicRecipes!, item => item.Id == recipe.Id);
        using var reviewed = await admin.PutAsJsonAsync($"{recipeApi}/{recipe.Id}/review", new ReviewRecipe("vegetarian", true));
        reviewed.EnsureSuccessStatusCode();
        var recipeSuggestions = await member.GetFromJsonAsync<MemberPlanSuggestions>(suggestions);
        Assert.Contains(recipeSuggestions!.Recipes, item => item.Id == recipe.Id);


        using var recipeSearch = await member.PostAsJsonAsync(suggestions + "/meals", new MealSuggestionRequest([recipeName]));
        recipeSearch.EnsureSuccessStatusCode();
        var recipeMatches = await recipeSearch.Content.ReadFromJsonAsync<MemberPlanSuggestions>();
        Assert.Contains(recipeMatches!.Meals, item => item.Id == chosen.Id);
        Assert.All(recipeMatches.Meals, item => Assert.Contains(recipeName, item.Schedule, StringComparison.OrdinalIgnoreCase));
        using var noRecipeMatch = await member.PostAsJsonAsync(suggestions + "/meals", new MealSuggestionRequest(["Unknown " + id]));
        noRecipeMatch.EnsureSuccessStatusCode();
        Assert.Empty((await noRecipeMatch.Content.ReadFromJsonAsync<MemberPlanSuggestions>())!.Meals);


        const string nutrition = "/api/v1/admin/nutrition";
        var ingredientCode = "TEST-" + id;
        using var ingredientSaved = await admin.PutAsJsonAsync($"{nutrition}/ingredients/{ingredientCode}",
            new SaveNutritionIngredientRequest("Test rice", 130, 2, null, 0, null, true));
        ingredientSaved.EnsureSuccessStatusCode();
        var ingredients = await admin.GetFromJsonAsync<List<NutritionIngredientOption>>($"{nutrition}/ingredients?search={ingredientCode}");
        var ingredient = Assert.Single(ingredients!);
        var mealIngredients = $"{nutrition}/meals/{chosen.Id}/ingredients";
        using var portionsSaved = await admin.PutAsJsonAsync(mealIngredients,
            new SaveMealIngredientsRequest([new(ingredient.Id, 150)]));
        portionsSaved.EnsureSuccessStatusCode();
        var totals = await admin.GetFromJsonAsync<MealNutritionResponse>(mealIngredients);
        Assert.NotNull(totals);
        Assert.Equal(195m, totals.EnergyKcal);
        Assert.Equal(3m, totals.ProteinGrams);
        Assert.Null(totals.CarbohydrateGrams);
        using var nutritionForbidden = await member.GetAsync(mealIngredients);
        Assert.Equal(HttpStatusCode.Forbidden, nutritionForbidden.StatusCode);

        Assert.All(results.Trainers, item => Assert.True(item.Available));

        var nutritionBatch = new MasterImportBatch<SaveNutritionIngredientRequest>("integration",
            [new(id, new("Imported oats " + id, 379, 13, 67, 6, null, true))]);
        using var importedNutrition = await admin.PostAsJsonAsync(nutrition + "/ingredients/imports", nutritionBatch);
        Assert.Equal(new MasterImportResult(1, 0), await importedNutrition.Content.ReadFromJsonAsync<MasterImportResult>());
        using var repeatedNutrition = await admin.PostAsJsonAsync(nutrition + "/ingredients/imports", nutritionBatch);
        Assert.Equal(new MasterImportResult(0, 1), await repeatedNutrition.Content.ReadFromJsonAsync<MasterImportResult>());
        var importedIngredients = await admin.GetFromJsonAsync<List<NutritionIngredientOption>>($"{nutrition}/ingredients?search=Imported%20oats%20{id}");
        Assert.False(Assert.Single(importedIngredients!).IsActive);
        Assert.Empty((await member.GetFromJsonAsync<List<NutritionIngredientOption>>($"/api/v1/nutrition/ingredients?search=Imported%20oats%20{id}"))!);

        var trainerBatch = new MasterImportBatch<ImportTrainer>("integration",
            [new(id, new("Imported trainer " + id, "Strength", "https://example.com/"))]);
        using var importedTrainer = await admin.PostAsJsonAsync("/api/v1/admin/trainers/imports", trainerBatch);
        Assert.Equal(new MasterImportResult(1, 0), await importedTrainer.Content.ReadFromJsonAsync<MasterImportResult>());
        var importedTrainers = await admin.GetFromJsonAsync<List<TrainerOption>>($"/api/v1/admin/trainers?search=Imported%20trainer%20{id}");
        var draftTrainer = Assert.Single(importedTrainers!);
        Assert.False(draftTrainer.Available);
        Assert.Empty((await member.GetFromJsonAsync<List<TrainerOption>>($"/api/v1/trainers?search=Imported%20trainer%20{id}"))!);
        using var publishedTrainer = await admin.PutAsJsonAsync("/api/v1/admin/trainers", draftTrainer with { Available = true });
        publishedTrainer.EnsureSuccessStatusCode();
        Assert.Equal(draftTrainer.Id, Assert.Single((await member.GetFromJsonAsync<List<TrainerOption>>($"/api/v1/trainers?search=Imported%20trainer%20{id}"))!).Id);


        using var updated = await member.PutAsJsonAsync(intake + "?preserveGym=true", new MemberPlanningIntake("Peanuts", "Knee restriction", null));
        updated.EnsureSuccessStatusCode();
        Assert.Equal("Member gym", (await updated.Content.ReadFromJsonAsync<MemberPlanningIntake>())?.GymName);
        results = await member.GetFromJsonAsync<MemberPlanSuggestions>(suggestions);
        Assert.NotNull(results);
        Assert.True(results.ExerciseReviewNeeded && results.MealReviewNeeded);
        using var allergySearch = await member.PostAsJsonAsync(suggestions + "/meals", new MealSuggestionRequest([recipeName]));
        allergySearch.EnsureSuccessStatusCode();
        var allergyResults = await allergySearch.Content.ReadFromJsonAsync<MemberPlanSuggestions>();
        Assert.True(allergyResults!.MealReviewNeeded);
        Assert.Empty(allergyResults.Meals);

        Assert.Empty(results.Meals);
        Assert.Empty(results.Recipes);
        Assert.Empty(results.Exercises);

        const string path = "/api/member/workout-plans";
        var assigned = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>(path + "/active/details");
        var exercise = assigned!.Days.SelectMany(day => day.Exercises).First().ExerciseId;
        var request = new CreateWorkoutPlanRequest
        {
            Name = "Linked diet " + id, DurationWeeks = 4, MealTemplateId = chosen.Id,
            Days = [new CreateWorkoutPlanDayRequest
            {
                DayNumber = 1, Name = "Training",
                Exercises = [new AddWorkoutPlanExerciseRequest { ExerciseId = exercise, ExerciseOrder = 1, Sets = 3, Reps = 8 }]
            }]
        };
        using var blocked = await member.PostAsJsonAsync(path + "/custom", request);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        using var cleared = await member.PutAsJsonAsync(intake, new MemberPlanningIntake("None", "None", "Member gym"));
        cleared.EnsureSuccessStatusCode();
        using var created = await member.PostAsJsonAsync(path + "/custom", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var plan = await created.Content.ReadFromJsonAsync<CreatedPlan>();
        using var saved = await member.PostAsJsonAsync($"{path}/{plan!.Id}/select",
            new SelectMemberPlanRequest(assigned.Assignment.StartDate));
        saved.EnsureSuccessStatusCode();
        var plans = await member.GetFromJsonAsync<List<MemberTrainingPlan>>(path + "/training");
        var selected = Assert.Single(plans!, item => item.WorkoutPlanId == plan.Id);
        var details = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>($"{path}/training/{selected.AssignmentId}");
        Assert.Equal(mealName, details?.MealPlanName);
        Assert.Equal(schedule, details?.MealSchedule);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2015-01-01")]
    public async Task PlanningRequiresAdultEligibilityButMeasurementsAreOptional(string? birthDate)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        using var updated = await member.PutAsJsonAsync($"/api/profiles/{fixture.Member.ProfileId}", new UpdateUserProfileRequest
        {
            FirstName = "Planning", LastName = "Member", CountryCode = "AE",
            DateOfBirth = birthDate is null ? null : DateOnly.ParseExact(birthDate, "yyyy-MM-dd")
        });
        updated.EnsureSuccessStatusCode();

        var profile = await updated.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(profile);
        Assert.Null(profile.HeightCm);
        Assert.Null(profile.WeightKg);

        var active = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>("/api/member/workout-plans/active/details");
        Assert.NotNull(active);
        using var suggestions = await member.GetAsync("/api/member/planning-suggestions");
        using var create = await member.PostAsJsonAsync("/api/member/workout-plans/custom", new CreateWorkoutPlanRequest());
        using var select = await member.PostAsJsonAsync($"/api/member/workout-plans/{active.Assignment.WorkoutPlanId}/select",
            new SelectMemberPlanRequest(active.Assignment.StartDate));
        foreach (var response in new[] { suggestions, create, select })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("ADULT_ELIGIBILITY_REQUIRED", await response.Content.ReadAsStringAsync());
        }
    }

    private sealed record CreatedPlan(Guid Id);
}
