using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.DietaryPreferences;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.Profiles;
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
        const string schedule = "Monday breakfast: vegetable poha";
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
        Assert.All(results.Trainers, item => Assert.True(item.Available));

        using var updated = await member.PutAsJsonAsync(intake, new MemberPlanningIntake("Peanuts", "Knee restriction", "Member gym"));
        updated.EnsureSuccessStatusCode();
        results = await member.GetFromJsonAsync<MemberPlanSuggestions>(suggestions);
        Assert.NotNull(results);
        Assert.True(results.ExerciseReviewNeeded && results.MealReviewNeeded);
        Assert.Empty(results.Meals);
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

    private sealed record CreatedPlan(Guid Id);
}
