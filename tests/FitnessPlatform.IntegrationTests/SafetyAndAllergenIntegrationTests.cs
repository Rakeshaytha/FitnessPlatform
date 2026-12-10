using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests;

public sealed class SafetyAndAllergenIntegrationTests
{
    [Fact]
    public async Task StructuredSafetyScreeningEnforcesPathwayHoldsAndClearsOnReevaluation()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);

        var initial = await member.GetFromJsonAsync<SafetyScreeningStatusResponse>("/api/member/safety-screening");
        Assert.NotNull(initial);
        Assert.Equal(SafetyPathwayStatuses.Unscreened, initial.TrainingPathwayStatus);

        // Unsure on acute symptoms holds training pathway and updates profile safety gate.
        using var holdResponse = await member.PutAsJsonAsync("/api/member/safety-screening",
            new SubmitSafetyScreeningRequest(
                SafetyScreeningAnswers.CurrentQuestionnaireVersion,
                "Unsure", "No", "No", "No", "No"));
        holdResponse.EnsureSuccessStatusCode();
        var held = (await holdResponse.Content.ReadFromJsonAsync<SafetyScreeningStatusResponse>())!;
        Assert.Equal(SafetyPathwayStatuses.Hold, held.TrainingPathwayStatus);
        Assert.Equal(SafetyPathwayStatuses.Eligible, held.NutritionPathwayStatus);
        Assert.Contains("ACUTE_SYMPTOMS_OR_INJURY", held.ActiveHoldCodes);

        var intakeAfterHold = await member.GetFromJsonAsync<MemberPlanningIntake>("/api/member/planning-intake/");
        Assert.NotNull(intakeAfterHold?.Injuries);
        Assert.StartsWith("SAFETY_HOLD:", intakeAfterHold!.Injuries, StringComparison.Ordinal);

        // Flagging nutrition holds safe-meals endpoint with 403 Forbidden.
        using var nutritionHold = await member.PutAsJsonAsync("/api/member/safety-screening",
            new SubmitSafetyScreeningRequest(
                SafetyScreeningAnswers.CurrentQuestionnaireVersion,
                "No", "No", "No", "Yes", "No"));
        nutritionHold.EnsureSuccessStatusCode();

        using var blockedMeals = await member.GetAsync("/api/member/nutrition/safe-meals");
        Assert.Equal(HttpStatusCode.Forbidden, blockedMeals.StatusCode);

        // Revisiting with all No clears both holds.
        using var clearedResponse = await member.PutAsJsonAsync("/api/member/safety-screening",
            new SubmitSafetyScreeningRequest(
                SafetyScreeningAnswers.CurrentQuestionnaireVersion,
                "No", "No", "No", "No", "No"));
        clearedResponse.EnsureSuccessStatusCode();
        var cleared = (await clearedResponse.Content.ReadFromJsonAsync<SafetyScreeningStatusResponse>())!;
        Assert.Equal(SafetyPathwayStatuses.Eligible, cleared.TrainingPathwayStatus);
        Assert.Equal(SafetyPathwayStatuses.Eligible, cleared.NutritionPathwayStatus);

        var intakeAfterClear = await member.GetFromJsonAsync<MemberPlanningIntake>("/api/member/planning-intake/");
        Assert.Equal("None", intakeAfterClear!.Injuries);
    }

    [Fact]
    public async Task SafeMealsDisqualifiesExcludedAndUnknownAllergensAndReturnsReviewedFallbackWhenEmpty()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);

        var uniqueCuisine = $"TestCuisine-{Guid.NewGuid():N}"[..24];
        Guid safeMealId;
        Guid peanutMealId;
        Guid unknownMealId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();

            var safeIng = new NutritionIngredient { Code = $"SAFE-{Guid.NewGuid():N}"[..20], Name = "Lentils", AllergenInformation = "None", IsActive = true };
            var peanutIng = new NutritionIngredient { Code = $"PNUT-{Guid.NewGuid():N}"[..20], Name = "Peanut Sauce", AllergenInformation = "Peanuts", IsActive = true };
            var unknownIng = new NutritionIngredient { Code = $"UNKN-{Guid.NewGuid():N}"[..20], Name = "Mystery Spice Mix", AllergenInformation = null, IsActive = true };
            db.AddRange(safeIng, peanutIng, unknownIng);

            var safeMeal = new MealTemplate { Name = "Dal and Rice", Cuisine = uniqueCuisine, DietType = "Vegetarian", Schedule = "Lunch", Published = true };
            var peanutMeal = new MealTemplate { Name = "Peanut Noodle Bowl", Cuisine = uniqueCuisine, DietType = "Vegetarian", Schedule = "Lunch", Published = true };
            var unknownMeal = new MealTemplate { Name = "House Curry", Cuisine = uniqueCuisine, DietType = "Vegetarian", Schedule = "Dinner", Published = true };
            db.AddRange(safeMeal, peanutMeal, unknownMeal);
            await db.SaveChangesAsync();

            db.AddRange(
                new MealTemplateIngredient { MealTemplateId = safeMeal.Id, NutritionIngredientId = safeIng.Id, Grams = 200 },
                new MealTemplateIngredient { MealTemplateId = peanutMeal.Id, NutritionIngredientId = peanutIng.Id, Grams = 100 },
                new MealTemplateIngredient { MealTemplateId = unknownMeal.Id, NutritionIngredientId = unknownIng.Id, Grams = 150 });
            await db.SaveChangesAsync();

            safeMealId = safeMeal.Id;
            peanutMealId = peanutMeal.Id;
            unknownMealId = unknownMeal.Id;
        }

        // Set member allergy exclusion to peanuts.
        using var setAllergy = await member.PutAsJsonAsync("/api/member/planning-intake/",
            new MemberPlanningIntake("Peanuts", "None", null));
        setAllergy.EnsureSuccessStatusCode();

        var result = await member.GetFromJsonAsync<SafeMealSearchResponse>(
            $"/api/member/nutrition/safe-meals?cuisine={Uri.EscapeDataString(uniqueCuisine)}");
        Assert.NotNull(result);
        Assert.Single(result.EligibleMeals);
        Assert.Equal(safeMealId, result.EligibleMeals[0].Id);
        Assert.DoesNotContain(result.EligibleMeals, m => m.Id == peanutMealId || m.Id == unknownMealId);
        Assert.Equal(1, result.ExcludedByAllergenCount);
        Assert.Equal(1, result.ExcludedByUnknownAllergenCount);
        Assert.Null(result.FallbackGuidance);

        // Query a diet with no matching meals -> reviewed fallback + edit preferences link.
        var emptyResult = await member.GetFromJsonAsync<SafeMealSearchResponse>(
            $"/api/member/nutrition/safe-meals?cuisine={Uri.EscapeDataString(uniqueCuisine)}&diet=Vegan");
        Assert.NotNull(emptyResult);
        Assert.Empty(emptyResult.EligibleMeals);
        Assert.False(string.IsNullOrWhiteSpace(emptyResult.FallbackGuidance));
        Assert.Equal("/profile", emptyResult.EditPreferencesRoute);
    }
}
