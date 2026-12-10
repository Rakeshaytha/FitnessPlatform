using FitnessPlatform.Contracts.WorkoutSessions;
using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.DietaryPreferences;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests;

public sealed class MemberPlanBuilderIntegrationTests
{
    [Fact]
    public async Task MembersCanSelectPublishedTemplatesAndUseOnlyTheirOwnCustomPlans()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var adminUser = await WorkoutSessionTestData.CreateAdminAsync(factory);
        var otherUser = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(admin, adminUser.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, otherUser.Email);

        const string root = "/api/member/workout-plans";
        using var diet = await member.PutAsJsonAsync($"/api/profiles/{fixture.Member.ProfileId}/dietary-preferences",
            new SaveDietaryPreferenceRequest { DietType = "Vegetarian", PreferredCuisine = "Indian" });
        diet.EnsureSuccessStatusCode();

        var active = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>(root + "/active/details");
        Assert.NotNull(active);
        var exercise = active.Days.SelectMany(day => day.Exercises).First().ExerciseId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
            var typedExercise = await db.Exercises.FindAsync(exercise);
            typedExercise!.ExerciseType = "Strength & Hypertrophy";
            await db.SaveChangesAsync();
        }

        var templateUri = $"/api/admin/workout-plans/{active.Assignment.WorkoutPlanId}";
        var template = await admin.GetFromJsonAsync<WorkoutPlanDetailResponse>(templateUri);
        Assert.NotNull(template);
        var name = $"Private test plan {Guid.NewGuid():N}";
        using var created = await member.PostAsJsonAsync(root + "/custom", new CreateWorkoutPlanRequest
        {
            Name = name, DurationWeeks = 4, NutritionGoal = "Support training",
            Days = [new CreateWorkoutPlanDayRequest
            {
                DayNumber = 1, Name = "Training",
                Exercises = [new AddWorkoutPlanExerciseRequest { ExerciseId = exercise, ExerciseOrder = 1, Sets = 3, Reps = 8 }]
            }]
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var search = Uri.EscapeDataString(name);
        var mine = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>($"{root}/catalog?search={search}&matchesDiet=true");
        var plan = Assert.Single(mine!.Items);
        Assert.True(plan.IsPersonal && plan.MatchesFoodPreferences);
        Assert.Equal("Indian", plan.Cuisine);
        Assert.Equal("Support training", plan.NutritionGoal);

        var privateTemplate = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{root}/catalog?search={search}&templatesOnly=true");
        Assert.Empty(privateTemplate!.Items);

        var theirs = await other.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>($"{root}/catalog?search={search}");
        Assert.Empty(theirs!.Items);
        using var adminDetails = await admin.GetAsync($"/api/admin/workout-plans/{plan.Id}");
        Assert.Equal(HttpStatusCode.NotFound, adminDetails.StatusCode);

        var date = new SelectMemberPlanRequest(active.Assignment.StartDate);
        using var forbidden = await other.PostAsJsonAsync($"{root}/{plan.Id}/select", date);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        using var selected = await member.PostAsJsonAsync($"{root}/{plan.Id}/select", date);
        Assert.Equal(HttpStatusCode.NoContent, selected.StatusCode);
        using var savedAgain = await member.PostAsJsonAsync($"{root}/{plan.Id}/select", date);
        Assert.Equal(HttpStatusCode.NoContent, savedAgain.StatusCode);
        var collection = await member.GetFromJsonAsync<List<MemberTrainingPlan>>(root + "/training");
        Assert.NotNull(collection);
        Assert.Contains(collection, item => item.WorkoutPlanId == template.Id);
        var saved = Assert.Single(collection, item => item.WorkoutPlanId == plan.Id);
        var custom = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>($"{root}/training/{saved.AssignmentId}");
        Assert.Equal(plan.Id, custom?.Assignment.WorkoutPlanId);
        var day = Assert.Single(custom!.Days);
        Assert.Equal(exercise, Assert.Single(day.Exercises).ExerciseId);
        using var otherDetails = await other.GetAsync($"{root}/training/{saved.AssignmentId}");
        Assert.Equal(HttpStatusCode.NotFound, otherDetails.StatusCode);
        using var started = await member.PostAsJsonAsync("/api/member/workout-sessions/start", new StartWorkoutSessionRequest
        {
            MemberWorkoutPlanAssignmentId = saved.AssignmentId,
            WorkoutPlanDayId = day.Id,
            TimeZoneId = "UTC"
        });
        Assert.True(started.IsSuccessStatusCode, await started.Content.ReadAsStringAsync());
        var stillAssigned = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>(root + "/active/details");
        Assert.Equal(template.Id, stillAssigned?.Assignment.WorkoutPlanId);

        var templates = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{root}/catalog?search={Uri.EscapeDataString(template.Name)}");
        Assert.Contains(templates!.Items, option => option.Id == template.Id && !option.IsPersonal);
        var trainingLocation = Uri.EscapeDataString(active.Assignment.TrainingLocation);
        var locationMatches = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{root}/catalog?templatesOnly=true&search={Uri.EscapeDataString(template.Name)}&trainingLocation={trainingLocation}");
        Assert.Contains(locationMatches!.Items, option => option.Id == template.Id);
        Assert.Equal(1, locationMatches.TotalPages);
        var muscleMismatch = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{root}/catalog?templatesOnly=true&search={Uri.EscapeDataString(template.Name)}&trainingLocation={trainingLocation}&muscleGroup=no-match");
        Assert.Empty(muscleMismatch!.Items);
        Assert.Equal(0, muscleMismatch.TotalPages);
        var matchingType = Uri.EscapeDataString("Strength & Hypertrophy");
        var typeMatches = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{root}/catalog?templatesOnly=true&search={Uri.EscapeDataString(template.Name)}&exerciseType={matchingType}");
        Assert.Contains(typeMatches!.Items, option => option.Id == template.Id);

        var categories = await member.GetFromJsonAsync<List<MemberPlanCategory>>($"{root}/categories");
        Assert.Contains(categories!, category => category.WorkoutType == "Strength & Hypertrophy");
        Assert.Contains(categories!, category => category.TrainingLocation == active.Assignment.TrainingLocation);
        foreach (var category in categories!)
        {
            var filter = category.TrainingLocation is { } venue
                ? $"trainingLocation={Uri.EscapeDataString(venue)}"
                : $"exerciseType={Uri.EscapeDataString(category.WorkoutType!)}";
            var matchingCatalog = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
                $"{root}/catalog?templatesOnly=true&{filter}");
            Assert.True(category.PlanCount > 0);
            Assert.Equal(matchingCatalog!.TotalRecords, category.PlanCount);
        }
        var typeMismatch = await member.GetFromJsonAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{root}/catalog?templatesOnly=true&search={Uri.EscapeDataString(template.Name)}&exerciseType=Cardio");
        Assert.Empty(typeMismatch!.Items);
        using var reselected = await member.PostAsJsonAsync($"{root}/{template.Id}/select", date);
        Assert.Equal(HttpStatusCode.NoContent, reselected.StatusCode);
    }
}
