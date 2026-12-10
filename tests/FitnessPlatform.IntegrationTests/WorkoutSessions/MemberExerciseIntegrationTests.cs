using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using System.Net;
using System.Net.Http.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class MemberExerciseIntegrationTests
{
    [Fact]
    public async Task CustomExerciseCanBeLoggedByItsCreatorOnly()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var member = await WorkoutSessionTestData.CreateUserAsync(factory);
        var nonOwner = await WorkoutSessionTestData.CreateUserAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(owner, member.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, nonOwner.Email);

        using var created = await owner.PostAsJsonAsync("/api/exercise-library/custom",
            new CreateMemberExercise("My plank variation", "Abdominals", null, "Home", "Mobility", null, "https://example.com/plank.png"));
        created.EnsureSuccessStatusCode();
        var item = await created.Content.ReadFromJsonAsync<MemberExerciseCreated>();
        Assert.NotNull(item);
        var path = $"/api/exercise-library/{item.Id}";
        using var owned = await owner.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, owned.StatusCode);
        Assert.Equal("Bodyweight", (await owned.Content.ReadFromJsonAsync<ExerciseResponse>())?.Equipment);
        using var hidden = await other.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        var groups = await owner.GetFromJsonAsync<List<ExerciseGroupTile>>("/api/exercise-library/groups");
        Assert.NotNull(groups);
        Assert.Contains(groups, group => group.Name == "Abdominals" && group.ImageUrl != null);

        const string category = "/api/exercise-library?muscleGroup=Abdominals";
        var ownerCategory = await owner.GetFromJsonAsync<List<ExerciseResponse>>(category);
        var otherCategory = await other.GetFromJsonAsync<List<ExerciseResponse>>(category);
        Assert.NotNull(ownerCategory);
        Assert.NotNull(otherCategory);
        Assert.Contains(ownerCategory, exercise => exercise.Id == item.Id && exercise.MuscleGroup == "Abdominals");
        Assert.DoesNotContain(otherCategory, exercise => exercise.Id == item.Id);

        const string plans = "/api/member/workout-plans";
        var plan = new CreateWorkoutPlanRequest
        {
            Name = "Private exercise plan", DurationWeeks = 4,
            Days = [new CreateWorkoutPlanDayRequest
            {
                DayNumber = 1, Name = "Training",
                Exercises = [new AddWorkoutPlanExerciseRequest { ExerciseId = item.Id, ExerciseOrder = 1, Sets = 3, Reps = 8 }]
            }]
        };
        using var invalidPlan = await other.PostAsJsonAsync(plans + "/custom", plan);
        Assert.Equal(HttpStatusCode.BadRequest, invalidPlan.StatusCode);
        using var newPlan = await owner.PostAsJsonAsync(plans + "/custom", plan);
        newPlan.EnsureSuccessStatusCode();
        var planId = (await newPlan.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
        using var selectedPlan = await owner.PostAsJsonAsync($"{plans}/{planId}/select",
            new SelectMemberPlanRequest(WorkoutSessionTestData.DefaultWorkoutDate));
        selectedPlan.EnsureSuccessStatusCode();
        var saved = await owner.GetFromJsonAsync<List<MemberTrainingPlan>>(plans + "/training");
        Assert.NotNull(saved);
        Assert.Equal("https://example.com/plank.png", Assert.Single(saved).ThumbnailUrl);

        const string logPath = "/api/member/workout-sessions/log-exercise";
        var log = new LogExerciseRequest(Guid.NewGuid(), item.Id, WorkoutSessionTestData.DefaultTimeZoneId, [new(DurationSeconds: 30)]);
        using var denied = await other.PostAsJsonAsync(logPath, log);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var logged = await owner.PostAsJsonAsync(logPath, log);
        logged.EnsureSuccessStatusCode();
        var detail = await logged.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(detail);
        var exercise = Assert.Single(detail.Exercises);
        var set = Assert.Single(exercise.Sets);
        var correction = $"/api/member/workout-sessions/{detail.Session.Id}/exercises/{exercise.Id}/sets/{set.Id}/duration";
        var request = new CorrectCompletedSetDurationRequest(1500, detail.Session.RowVersion);
        using var forbidden = await other.PatchAsJsonAsync(correction, request);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        using var corrected = await owner.PatchAsJsonAsync(correction, request);
        corrected.EnsureSuccessStatusCode();
        var updated = await corrected.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(updated);
        Assert.Equal(1500, updated.Session.TotalDurationSeconds);
        Assert.Equal(1500, Assert.Single(Assert.Single(updated.Exercises).Sets).ActualDurationSeconds);
        using var stale = await owner.PatchAsJsonAsync(correction, request);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var history = await owner.GetFromJsonAsync<WorkoutSessionHistoryResponse>("/api/member/workout-sessions/history");
        Assert.NotNull(history);
        Assert.Equal("https://example.com/plank.png", Assert.Single(history.Sessions).ThumbnailUrl);
    }
}
