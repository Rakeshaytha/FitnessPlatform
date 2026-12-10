using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class DirectExerciseLoggingIntegrationTests
{
    [Fact]
    public async Task DeleteAndReplayCannotResurrectEditedManualWorkout()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var another = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(client, member.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, another.Email);
        var catalog = await WorkoutSessionTestData.CreateWorkoutPlanAsync(factory);
        const string route = "/api/member/workout-sessions";
        var request = new LogExerciseRequest(Guid.NewGuid(), catalog.CardioExerciseId, "UTC", [new(DurationSeconds: 40)]);
        using var created = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var original = (await created.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!;
        var exercise = Assert.Single(original.Exercises);
        var set = Assert.Single(exercise.Sets);
        using var edited = await client.PatchAsJsonAsync($"{route}/{request.EntryId}/exercises/{exercise.Id}/sets/{set.Id}/duration",
            new CorrectCompletedSetDurationRequest(55, original.Session.RowVersion));
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var current = (await edited.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!;
        Assert.Equal(55, Assert.Single(Assert.Single(current.Exercises).Sets).ActualDurationSeconds);
        var deleteRoute = $"{route}/manual/{request.EntryId}/delete";
        using var denied = await other.PostAsJsonAsync(deleteRoute, new DeleteManualWorkoutRequest(current.Session.RowVersion));
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var stale = await client.PostAsJsonAsync(deleteRoute, new DeleteManualWorkoutRequest(original.Session.RowVersion));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var deleted = await client.PostAsJsonAsync(deleteRoute, new DeleteManualWorkoutRequest(current.Session.RowVersion));
        using var deleteRetry = await client.PostAsJsonAsync(deleteRoute, new DeleteManualWorkoutRequest(current.Session.RowVersion));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleteRetry.StatusCode);
        using var replay = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        var history = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(route + "/history");
        Assert.Empty(history!.Sessions);
    }

    [Fact]
    public async Task OfflineReplayPreservesOriginalDateAndWritesOnlyOneSession()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(client, member.Email);
        var catalog = await WorkoutSessionTestData.CreateWorkoutPlanAsync(factory);
        var recorded = WorkoutSessionTestData.DefaultUtcNow.AddDays(-2);
        var request = new LogExerciseRequest(Guid.NewGuid(), catalog.StrengthExerciseId, "UTC", [new(8, 20)])
        {
            RecordedAt = recorded
        };
        const string route = "/api/member/workout-sessions";
        using var first = await client.PostAsJsonAsync(route + "/log-exercise", request);
        using var retry = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var history = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(route + "/history");
        var session = Assert.Single(history!.Sessions);
        Assert.Equal(request.EntryId, session.Id);
        Assert.Equal(DateOnly.FromDateTime(recorded.UtcDateTime), session.WorkoutDate);
    }

    [Fact]
    public async Task MemberWithoutAnAssignmentCanLogApprovedExerciseAndSeeItInHistory()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var another = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(client, member.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, another.Email);
        var catalog = await WorkoutSessionTestData.CreateWorkoutPlanAsync(factory);
        const string route = "/api/member/workout-sessions";
        var request = new LogExerciseRequest(Guid.NewGuid(), catalog.StrengthExerciseId, "UTC",
            [new(8, 20.5m) { Rpe = 7.5m, Notes = "Controlled tempo" }, new(DurationSeconds: 30)]);

        using var invalid = await client.PostAsJsonAsync(route + "/log-exercise", request with { Sets = [new(WeightKg: 10)] });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var recorded = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        var saved = await recorded.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        var firstSet = Assert.Single(saved!.Exercises).Sets.OrderBy(set => set.SetNumber).First();
        Assert.Equal(7.5m, firstSet.Rpe);
        Assert.Equal("Controlled tempo", firstSet.Notes);
        using var repeated = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        using var conflict = await client.PostAsJsonAsync(route + "/log-exercise", request with { Sets = [request.Sets[0] with { Notes = "Changed notes" }, request.Sets[1]] });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var history = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(route + "/history");
        var entry = Assert.Single(history!.Sessions);
        Assert.Equal(request.EntryId, entry.Id);
        Assert.Null(entry.WorkoutPlanId);
        Assert.Equal("Completed", entry.Status);
        var summary = await client.GetFromJsonAsync<WorkoutSessionSummaryResponse>($"{route}/{entry.Id}/summary");
        Assert.Equal(2, summary!.CompletedSets);
        Assert.Equal(164m, summary.TotalVolumeKg);
        Assert.Equal(30, summary.TotalActualDurationSeconds);
        var trendRoute = $"{route}/exercises/{catalog.StrengthExerciseId}/trend";
        var trend = await client.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>(trendRoute);
        Assert.Collection(trend!,
            point => { Assert.Equal(30, point.DurationSeconds); Assert.False(point.FromPlan); },
            point => { Assert.Equal(20.5m, point.WeightKg); Assert.Equal(8, point.Reps); });
        Assert.Empty((await other.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>(trendRoute))!);

        var sessionDate = entry.WorkoutDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var nextDate = entry.WorkoutDate.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var sameDate = $"{trendRoute}?fromDate={sessionDate}&toDate={sessionDate}";
        Assert.Equal(trend!, await client.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>(sameDate));
        Assert.Empty((await client.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>($"{trendRoute}?fromDate={nextDate}"))!);
        Assert.Empty((await client.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>($"{sameDate}&assignmentId={Guid.NewGuid()}"))!);
        Assert.Empty((await other.GetFromJsonAsync<List<WorkoutExerciseTrendPoint>>(sameDate))!);
        using var reversed = await client.GetAsync($"{trendRoute}?fromDate={nextDate}&toDate={sessionDate}");
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);

        using var forbidden = await other.GetAsync($"{route}/{entry.Id}/summary");
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);

        Assert.Equal(164m, entry.RecordedVolumeKg);
        Assert.Equal(20.5m, entry.PeakSetWeightKg);
        var search = Uri.EscapeDataString(entry.WorkoutDayName);
        var matches = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>($"{route}/history?search={search}&pageSize=1");
        Assert.Equal(entry.Id, Assert.Single(matches!.Sessions).Id);
        var missing = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>($"{route}/history?search=no-matching-workout");
        Assert.Equal(0, missing!.TotalRecords);

        using var cardioLog = await client.PostAsJsonAsync(route + "/log-exercise",
            new LogExerciseRequest(Guid.NewGuid(), catalog.CardioExerciseId, "UTC", [new(DurationSeconds: 60)]));
        Assert.Equal(HttpStatusCode.Created, cardioLog.StatusCode);
        var cardio = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>($"{route}/history?cardioOnly=true");
        Assert.NotEqual(entry.Id, Assert.Single(cardio!.Sessions).Id);
        var isolated = await other.GetFromJsonAsync<WorkoutSessionHistoryResponse>($"{route}/history?search={search}&cardioOnly=true");
        Assert.Empty(isolated!.Sessions);
    }
}
