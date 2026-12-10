using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class OfflinePlanWorkoutIntegrationTests
{
    [Fact]
    public async Task ReplayedOfflineWorkoutKeepsPlanVersionAndExactlyOneCopyOfEverySet()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, owner,
            startDate: WorkoutSessionTestData.DefaultWorkoutDate.AddDays(-4));
        var otherMember = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(other, otherMember.Email);

        var started = WorkoutSessionTestData.DefaultUtcNow.AddDays(-1).AddMinutes(-20);
        var request = new FinishOfflineWorkoutRequest(Guid.NewGuid(), fixture.AssignmentId, fixture.Plan.PlanId,
            fixture.Plan.VersionNumber, fixture.Plan.TrainingDayId, WorkoutSessionTestData.DefaultTimeZoneId, started,
            started.AddMinutes(16),
            [
                new(fixture.Plan.StrengthPlanExerciseId, [new(Reps: 9, WeightKg: 23), new(Reps: 8, WeightKg: 25)]),
                new(fixture.Plan.CardioPlanExerciseId, [new(DurationSeconds: 90)])
            ]);
        const string route = "/api/member/workout-sessions";
        using var forbidden = await other.PostAsJsonAsync(route + "/offline-finish", request);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);

        var invalid = request with { Exercises = [request.Exercises[0], new(fixture.Plan.CardioPlanExerciseId, [new(DurationSeconds: -1)])] };
        using var rejected = await owner.PostAsJsonAsync(route + "/offline-finish", invalid);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var empty = await owner.GetFromJsonAsync<WorkoutSessionHistoryResponse>(route + "/history");
        Assert.Empty(empty!.Sessions);

        using var saved = await owner.PostAsJsonAsync(route + "/offline-finish", request);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        using var replay = await owner.PostAsJsonAsync(route + "/offline-finish", request);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        using var modified = await owner.PostAsJsonAsync(route + "/offline-finish",
            request with { FinishedAt = request.FinishedAt.AddSeconds(1) });
        Assert.Equal(HttpStatusCode.Conflict, modified.StatusCode);

        var session = (await replay.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>())!;
        Assert.Equal(fixture.AssignmentId, session.Session.MemberWorkoutPlanAssignmentId);
        Assert.Equal(fixture.Plan.PlanId, session.Session.WorkoutPlanId);
        Assert.Equal(fixture.Plan.VersionNumber, session.Session.WorkoutPlanVersionNumber);
        Assert.Equal(WorkoutSessionTestData.DefaultWorkoutDate.AddDays(-1), session.Session.WorkoutDate);
        Assert.Equal("Completed", session.Session.Status);
        Assert.Equal(new int?[] { 9, 8 }, session.Exercises[0].Sets.Select(set => set.ActualReps));
        Assert.Equal(90, Assert.Single(session.Exercises[1].Sets).ActualDurationSeconds);

        var history = await owner.GetFromJsonAsync<WorkoutSessionHistoryResponse>(route + "/history");
        Assert.Equal(request.SessionId, Assert.Single(history!.Sessions).Id);
        var summary = await owner.GetFromJsonAsync<WorkoutSessionSummaryResponse>($"{route}/{request.SessionId}/summary");
        Assert.Equal(3, summary!.CompletedSets);
    }
}
