using System.Net.Http.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class HealthWorkoutImportTests
{
    [Fact]
    public async Task RepeatedImportCountsActivityOnceInHistoryAndAnalytics()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var memberClient = WorkoutSessionTestData.CreateClient(factory);
        using var otherClient = WorkoutSessionTestData.CreateClient(factory);
        var member = await WorkoutSessionTestData.CreateUserAsync(factory);
        var other = await WorkoutSessionTestData.CreateUserAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(memberClient, member.Email);
        await WorkoutSessionTestData.AuthenticateAsync(otherClient, other.Email);
        var date = WorkoutSessionTestData.DefaultWorkoutDate.AddDays(-1);
        var start = new DateTimeOffset(date.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        var request = new ImportHealthWorkoutsRequest([new("Cycling", start, start.AddMinutes(25))]);
        const string sessions = "/api/member/workout-sessions";
        var route = sessions + "/health-connect/import";

        using var first = await memberClient.PostAsJsonAsync(route, request);
        first.EnsureSuccessStatusCode();
        Assert.Equal(new HealthWorkoutImportResult(1, 0), await first.Content.ReadFromJsonAsync<HealthWorkoutImportResult>());
        using var second = await memberClient.PostAsJsonAsync(route, request);
        second.EnsureSuccessStatusCode();
        Assert.Equal(new HealthWorkoutImportResult(0, 1), await second.Content.ReadFromJsonAsync<HealthWorkoutImportResult>());

        var shifted = new ImportHealthWorkoutsRequest([new("Cycling", start.AddSeconds(12), start.AddMinutes(25).AddSeconds(8))]);
        using var fromApple = await memberClient.PostAsJsonAsync(sessions + "/apple-health/import", shifted);
        fromApple.EnsureSuccessStatusCode();
        Assert.Equal(new HealthWorkoutImportResult(0, 1), await fromApple.Content.ReadFromJsonAsync<HealthWorkoutImportResult>());

        var history = await memberClient.GetFromJsonAsync<WorkoutSessionHistoryResponse>(sessions + "/history");
        Assert.Equal("Health Connect", Assert.Single(history!.Sessions).HealthSource);
        var otherHistory = await otherClient.GetFromJsonAsync<WorkoutSessionHistoryResponse>(sessions + "/history");
        Assert.Empty(otherHistory!.Sessions);

        var analytics = await memberClient.GetFromJsonAsync<WorkoutAnalyticsResponse>(
            $"{sessions}/analytics?fromDate={date:yyyy-MM-dd}&toDate={date:yyyy-MM-dd}&grouping=Source");
        Assert.NotNull(analytics);
        Assert.Equal(1500, analytics.Totals.CardioSeconds);
        Assert.Equal(1, analytics.Totals.Workouts);
        Assert.Equal(1, analytics.Totals.TrainingDays);
        Assert.Equal(0, analytics.Totals.Sets);
        Assert.Equal("Health Connect", Assert.Single(analytics.Series).Label);
    }

    [Fact]
    public async Task ConfirmedMatchUsesWearableMeasurementsOnceAndBlocksExport()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        const string root = "/api/member/workout-sessions";
        var date = WorkoutSessionTestData.DefaultWorkoutDate;
        var measuredAt = new DateTimeOffset(date.ToDateTime(new TimeOnly(0, 15)), TimeSpan.FromHours(4));
        var initial = new ImportHealthWorkout("Running", measuredAt, measuredAt.AddMinutes(20), "device-workout-1", 3000);
        using var imported = await client.PostAsJsonAsync(root + "/health-connect/import", new ImportHealthWorkoutsRequest([initial]));
        imported.EnsureSuccessStatusCode();

        var raw = Assert.Single((await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(root + "/history"))!.Sessions);
        Assert.False(raw.CanExportToHealth);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await client.GetAsync($"{root}/{raw.Id}/health-export")).StatusCode);

        using var started = await client.PostAsJsonAsync(root + "/start", WorkoutSessionTestData.CreateStartRequest(fixture));
        started.EnsureSuccessStatusCode();
        var plan = (await started.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!;
        var strength = plan.Exercises.Single(exercise => exercise.ExerciseId == fixture.Plan.StrengthExerciseId);
        var cardio = plan.Exercises.Single(exercise => exercise.ExerciseId == fixture.Plan.CardioExerciseId);
        Assert.Null(strength.WearableActivity);
        Assert.Equal("Running", cardio.WearableActivity);

        var planPath = $"{root}/{plan.Session.Id}";
        var linkPath = $"{planPath}/exercises/{cardio.Id}/synced-workouts";
        var options = await client.GetFromJsonAsync<List<SyncedWorkoutOption>>(linkPath);
        var option = Assert.Single(options!);
        Assert.Equal(raw.Id, option.Id);
        var apply = new UseSyncedWorkoutRequest(option.Id, plan.Session.RowVersion);
        using var applied = await client.PostAsJsonAsync(linkPath, apply);
        applied.EnsureSuccessStatusCode();
        var updated = (await applied.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!;
        Assert.True(updated.Session.IncludesSyncedWorkout);
        var measured = Assert.Single(updated.Exercises.Single(exercise => exercise.Id == cardio.Id).Sets, set => set.Status == "Completed");
        Assert.Equal(1200, measured.ActualDurationSeconds);
        Assert.Equal(3000, measured.ActualDistanceMeters);

        using var retry = await client.PostAsJsonAsync(linkPath, apply);
        retry.EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<List<SyncedWorkoutOption>>(linkPath))!);

        using var refreshed = await client.PostAsJsonAsync(root + "/health-connect/import",
            new ImportHealthWorkoutsRequest([initial with { End = measuredAt.AddMinutes(22), DistanceMeters = 3300 }]));
        refreshed.EnsureSuccessStatusCode();
        Assert.Equal(new HealthWorkoutImportResult(0, 1), await refreshed.Content.ReadFromJsonAsync<HealthWorkoutImportResult>());

        using var skipped = await client.PostAsJsonAsync($"{planPath}/exercises/{strength.Id}/skip",
            new SkipWorkoutSessionExerciseRequest { RowVersion = updated.Session.RowVersion });
        skipped.EnsureSuccessStatusCode();
        var skippedPlan = (await skipped.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!;
        using var completed = await client.PostAsJsonAsync($"{planPath}/complete",
            new WorkoutSessionConcurrencyRequest { RowVersion = skippedPlan.Session.RowVersion });
        completed.EnsureSuccessStatusCode();
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await client.GetAsync($"{planPath}/health-export")).StatusCode);

        var onlyHistory = Assert.Single((await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(root + "/history"))!.Sessions);
        Assert.Equal(plan.Session.Id, onlyHistory.Id);
        var analytics = await client.GetFromJsonAsync<WorkoutAnalyticsResponse>(
            $"{root}/analytics?fromDate={date:yyyy-MM-dd}&toDate={date:yyyy-MM-dd}");
        Assert.Equal(1, analytics!.Totals.Workouts);
        Assert.Equal(1320, analytics.Totals.CardioSeconds);
    }

    [Fact]
    public async Task LibraryFilterUsesTheSameEligibilityAsTheBadgeBeforePaging()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);

        var detail = await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>(
            $"/api/exercise-library/{fixture.Plan.CardioExerciseId}");
        Assert.Equal("Running", detail!["wearableActivity"]!.GetValue<string>());

        var filtered = await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonArray>(
            "/api/exercise-library?search=Integration%20Test&wearableOnly=true&page=1&pageSize=1");
        var cardio = Assert.Single(filtered!);
        Assert.Equal("Running", cardio!["wearableActivity"]!.GetValue<string>());

        var strength = await client.GetFromJsonAsync<FitnessPlatform.Contracts.Exercises.ExerciseResponse>(
            $"/api/exercise-library/{fixture.Plan.StrengthExerciseId}");
        var excluded = await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonArray>(
            $"/api/exercise-library?search={Uri.EscapeDataString(strength!.Code)}&wearableOnly=true");
        Assert.Empty(excluded!);
    }
}
