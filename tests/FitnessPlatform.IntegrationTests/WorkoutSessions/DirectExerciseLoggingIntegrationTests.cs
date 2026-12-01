using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class DirectExerciseLoggingIntegrationTests
{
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
            [new(8, 20.5m), new(DurationSeconds: 30)]);

        using var invalid = await client.PostAsJsonAsync(route + "/log-exercise", request with { Sets = [new(WeightKg: 10)] });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var recorded = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        using var repeated = await client.PostAsJsonAsync(route + "/log-exercise", request);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        using var conflict = await client.PostAsJsonAsync(route + "/log-exercise", request with { Sets = [new(7, 20.5m)] });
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

        using var forbidden = await other.GetAsync($"{route}/{entry.Id}/summary");
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
    }
}
