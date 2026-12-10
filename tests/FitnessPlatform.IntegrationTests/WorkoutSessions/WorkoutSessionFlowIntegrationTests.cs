using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionFlowIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoggingMode_ControlsStartingAnotherExercise(bool freestyle)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        if (freestyle)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
            var day = await db.WorkoutPlanDays.SingleAsync(item => item.Id == fixture.Plan.TrainingDayId);
            day.AllowFreestyle = true;
            await db.SaveChangesAsync();
        }

        var session = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        Assert.Equal(freestyle, session.Session.AllowFreestyle);
        var first = session.Exercises.First();
        var second = session.Exercises.Last();
        var root = $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises";
        session = await TransitionAsync(client, $"{root}/{first.Id}/start", session);
        if (!freestyle)
        {
            await AssertConflictAsync(client, $"{root}/{second.Id}/start", session, "WORKOUT_SESSION_EXERCISE_ALREADY_IN_PROGRESS");
            return;
        }

        session = await TransitionAsync(client, $"{root}/{second.Id}/start", session);
        Assert.Equal(2, session.Exercises.Count(item => item.Status == WorkoutSessionExerciseStatuses.InProgress));
        session = await AddSetAsync(client, $"{root}/{second.Id}", session);
        session = await AddSetAsync(client, $"{root}/{first.Id}", session);
        Assert.Single(session.Exercises.Single(item => item.Id == first.Id).Sets);
        Assert.Single(session.Exercises.Single(item => item.Id == second.Id).Sets);
    }

    [Fact]
    public async Task IndependentLogging_FinishesInOneSessionAndKeepsLoggedSets()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var session = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var first = session.Exercises.First();
        var second = session.Exercises.Last();
        var root = $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}";
        var secondPath = $"{root}/exercises/{second.Id}";

        session = await TransitionAsync(client, $"{secondPath}/start", session);
        using (var openFirst = await client.PostAsJsonAsync($"{root}/exercises/{first.Id}/start",
            new WorkoutSessionConcurrencyRequest { RowVersion = session.Session.RowVersion, AllowIndependentExercises = true }))
        {
            session = await ReadAsync(openFirst, session);
        }
        Assert.True(session.Session.AllowFreestyle);
        session = await AddSetAsync(client, secondPath, session);
        var workingSet = Assert.Single(session.Exercises.Single(item => item.Id == second.Id).Sets);
        using (var recorded = await client.PostAsJsonAsync($"{secondPath}/sets/{workingSet.Id}/complete",
            new CompleteWorkoutSessionSetRequest { RowVersion = session.Session.RowVersion, ActualReps = 8, ActualWeightKg = 40m }))
        {
            session = await ReadAsync(recorded, session);
        }
        session = await AddSetAsync(client, secondPath, session);

        await AssertConflictAsync(client, $"{root}/complete", session, "WORKOUT_SESSION_EXERCISES_UNFINISHED");
        using var finish = await client.PostAsJsonAsync($"{root}/complete",
            new WorkoutSessionConcurrencyRequest { RowVersion = session.Session.RowVersion, FinishUnfinishedExercises = true });
        session = await ReadAsync(finish, session);

        Assert.Equal(WorkoutSessionStatuses.Completed, session.Session.Status);
        Assert.Equal(WorkoutSessionExerciseStatuses.Skipped, session.Exercises.Single(item => item.Id == first.Id).Status);
        var savedExercise = session.Exercises.Single(item => item.Id == second.Id);
        Assert.Equal(WorkoutSessionExerciseStatuses.Completed, savedExercise.Status);
        Assert.Equal(new[] { WorkoutSessionSetStatuses.Completed, WorkoutSessionSetStatuses.Skipped },
            savedExercise.Sets.OrderBy(set => set.SetNumber).Select(set => set.Status));
        var history = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>($"{WorkoutSessionExecutionTestData.Route}/history");
        Assert.Equal(session.Session.Id, Assert.Single(history!.Sessions).Id);
    }


    [Fact]
    public async Task FinishWorkout_ReportsHistorySummaryRecordsAndProgression()
    {
        var clock = new MutableTimeProvider(WorkoutSessionTestData.DefaultUtcNow);
        using var factory = new FitnessPlatformWebApplicationFactory(clock);
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var session = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var root = $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}";
        var first = session.Exercises.First();
        var second = session.Exercises.Last();
        Assert.NotEqual(first.Id, second.Id);
        var firstRoute = $"{root}/exercises/{first.Id}";
        var secondRoute = $"{root}/exercises/{second.Id}";

        using (var response = await client.PutAsJsonAsync($"{root}/notes",
            new UpdateWorkoutSessionNotesRequest { RowVersion = session.Session.RowVersion, Notes = "  Good session  " }))
        {
            session = await ReadAsync(response, session);
            Assert.Equal("Good session", session.Session.Notes);
        }

        clock.Advance(TimeSpan.FromSeconds(30));
        session = await TransitionAsync(client, $"{root}/pause", session);
        Assert.Equal(WorkoutSessionStatuses.Paused, session.Session.Status);
        clock.Advance(TimeSpan.FromSeconds(40));
        session = await TransitionAsync(client, $"{root}/resume", session);
        Assert.Equal(40, session.Session.TotalPausedSeconds);
        Assert.Null(session.Session.PausedAtUtc);

        session = await WorkoutSessionExecutionTestData.StartExerciseAsync(
            client, session.Session.Id, first.Id, session.Session.RowVersion);
        await AssertConflictAsync(client, $"{firstRoute}/complete", session, "WORKOUT_SESSION_EXERCISE_SETS_UNFINISHED");
        for (var i = 0; i < first.PlannedSets; i++)
        {
            session = await AddSetAsync(client, firstRoute, session);
            var set = session.Exercises.Single(x => x.Id == first.Id).Sets.Last();
            using var complete = await client.PostAsJsonAsync($"{firstRoute}/sets/{set.Id}/complete",
                new CompleteWorkoutSessionSetRequest
                {
                    RowVersion = session.Session.RowVersion, ActualReps = first.PlannedReps, ActualWeightKg = 40m
                });
            session = await ReadAsync(complete, session);
        }

        session = await TransitionAsync(client, $"{firstRoute}/complete", session);
        Assert.Equal(WorkoutSessionExerciseStatuses.Completed, session.Exercises.Single(x => x.Id == first.Id).Status);
        await AssertConflictAsync(client, $"{root}/complete", session, "WORKOUT_SESSION_EXERCISES_UNFINISHED");
        session = await WorkoutSessionExecutionTestData.StartExerciseAsync(
            client, session.Session.Id, second.Id, session.Session.RowVersion);
        session = await AddSetAsync(client, secondRoute, session);
        using (var skip = await client.PostAsJsonAsync($"{secondRoute}/skip",
            new SkipWorkoutSessionExerciseRequest { RowVersion = session.Session.RowVersion, SkipReason = "  time  " }))
        {
            session = await ReadAsync(skip, session);
        }
        var skipped = session.Exercises.Single(x => x.Id == second.Id);
        Assert.Equal(WorkoutSessionExerciseStatuses.Skipped, skipped.Status);
        Assert.Equal("time", skipped.SkipReason);
        Assert.Equal(WorkoutSessionSetStatuses.Skipped, Assert.Single(skipped.Sets).Status);

        clock.Advance(TimeSpan.FromSeconds(50));
        session = await TransitionAsync(client, $"{root}/complete", session);
        Assert.Equal(WorkoutSessionStatuses.Completed, session.Session.Status);
        Assert.Equal(80, session.Session.TotalDurationSeconds);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, session.Session.CompletedAtUtc);

        var summary = await client.GetFromJsonAsync<WorkoutSessionSummaryResponse>($"{root}/summary");
        Assert.NotNull(summary);
        Assert.Equal(session.Session.Id, summary.WorkoutSessionId);
        Assert.Equal(first.PlannedSets, summary.CompletedSets);
        Assert.Equal(first.PlannedSets * first.PlannedReps * 40m, summary.TotalVolumeKg);

        var historyRoute = $"{WorkoutSessionExecutionTestData.Route}/history";
        var history = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(historyRoute);
        Assert.NotNull(history);
        Assert.Equal(20, history.PageSize);
        Assert.Equal(session.Session.Id, Assert.Single(history.Sessions).Id);
        var date = session.Session.WorkoutDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var filtered = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(
            $"{historyRoute}?status=Completed&fromDate={date}&toDate={date}&pageSize=1");
        Assert.NotNull(filtered);
        Assert.Equal(1, filtered.TotalRecords);
        Assert.Single(filtered.Sessions);

        var recordExercisesRoute = $"{WorkoutSessionExecutionTestData.Route}/personal-records/exercises";
        var recordExercises = await client.GetFromJsonAsync<List<WorkoutPersonalRecordExerciseResponse>>(recordExercisesRoute);
        Assert.NotNull(recordExercises);
        var recordExercise = Assert.Single(recordExercises);
        Assert.Equal(first.ExerciseId, recordExercise.ExerciseId);
        Assert.Equal(first.ExerciseName, recordExercise.ExerciseName);

        var analytics = $"{WorkoutSessionExecutionTestData.Route}/exercises/{first.ExerciseId}";
        var records = await client.GetFromJsonAsync<WorkoutExercisePersonalRecordsResponse>($"{analytics}/personal-records");
        Assert.NotNull(records);
        Assert.Equal(40m, records.MaxWeightKg);
        Assert.Equal(first.PlannedReps, records.MaxReps);
        Assert.Equal(first.PlannedReps * 40m, records.MaxSetVolumeKg);
        var progression = await client.GetFromJsonAsync<WorkoutExerciseProgressionResponse>($"{analytics}/progression");
        Assert.NotNull(progression);
        Assert.Equal("ConsiderIncreasingLoad", progression.Recommendation);
        Assert.Equal(session.Session.Id, progression.WorkoutSessionId);

        var analyticsRoute = $"{WorkoutSessionExecutionTestData.Route}/analytics";
        using var direct = await client.PostAsJsonAsync($"{WorkoutSessionExecutionTestData.Route}/log-exercise",
            new LogExerciseRequest(Guid.NewGuid(), first.ExerciseId, session.Session.TimeZoneId, [new(5, 10m), new(DurationSeconds: 30)]));
        direct.EnsureSuccessStatusCode();

        var planReport = await client.GetFromJsonAsync<WorkoutAnalyticsResponse>(
            $"{analyticsRoute}?grouping=Plan&interval=Day&fromDate={date}&toDate={date}");
        Assert.NotNull(planReport);
        Assert.Equal(2, planReport.Totals.Workouts);
        Assert.Equal(1, planReport.Totals.TrainingDays);
        Assert.Equal(2, planReport.Totals.ExercisesPerformed);
        Assert.Equal(Math.Max(5, first.PlannedReps), planReport.Totals.PeakReps);
        Assert.Equal(planReport.Totals, Assert.Single(planReport.OverallPoints).Totals);
        var scopedRoute = $"{analyticsRoute}?grouping=Exercise&interval=Day&fromDate={date}&toDate={date}&assignmentId={session.Session.MemberWorkoutPlanAssignmentId}";
        var scoped = await client.GetFromJsonAsync<WorkoutAnalyticsResponse>(scopedRoute);
        Assert.NotNull(scoped);
        Assert.Equal(1, scoped.Totals.Workouts);
        Assert.Equal(1, scoped.Totals.ExercisesPerformed);
        Assert.Equal(first.PlannedSets, scoped.Totals.Sets);
        var adherence = Assert.Single(planReport.PlanAdherence);
        Assert.Equal(1, adherence.LoggedTrainingDays);
        Assert.Equal(2, adherence.PlannedExercises);
        Assert.Equal(1, adherence.CompletedExercises);
        Assert.Null(adherence.TargetPercent);
        Assert.Equal(first.PlannedSets + 2, planReport.Totals.Sets);
        Assert.Equal(first.PlannedSets * first.PlannedReps * 40m + 50m, planReport.Totals.VolumeKg);
        Assert.Equal(40m, planReport.Totals.PeakWeightKg);
        Assert.Equal(30L, planReport.Totals.ExerciseSeconds);
        Assert.Equal(2, planReport.Series.Count);
        Assert.Equal(2, Assert.Single(planReport.Series, item => item.Key == "standalone").Totals.Sets);
        Assert.Equal(first.PlannedSets, Assert.Single(planReport.Series, item => item.Key != "standalone").Totals.Sets);
        Assert.All(planReport.Series, item => Assert.Equal(session.Session.WorkoutDate, Assert.Single(item.Points).PeriodStart));

        foreach (var grouping in new[] { "Exercise", "MuscleGroup", "Equipment", "BodyPart", "Weekday" })
        {
            var groupReport = await client.GetFromJsonAsync<WorkoutAnalyticsResponse>(
                $"{analyticsRoute}?grouping={grouping}&interval=Month&fromDate={date}&toDate={date}");
            var groupSeries = Assert.Single(groupReport!.Series);
            Assert.Equal(2, groupSeries.Totals.Workouts);
            Assert.Equal(1, Assert.Single(groupSeries.Points).PeriodStart.Day);
        }
        var sourceReport = await client.GetFromJsonAsync<WorkoutAnalyticsResponse>(
            $"{analyticsRoute}?grouping=Source&interval=Week&fromDate={date}&toDate={date}");
        Assert.Equal(new[] { "direct", "plan" }, sourceReport!.Series.Select(item => item.Key).Order());
        Assert.All(sourceReport.Series, item => Assert.Equal(DayOfWeek.Monday, Assert.Single(item.Points).PeriodStart.DayOfWeek));
        using var invalidAnalytics = await client.GetAsync($"{analyticsRoute}?fromDate=2020-01-01&toDate={date}");
        Assert.Equal(HttpStatusCode.BadRequest, invalidAnalytics.StatusCode);

        using var other = WorkoutSessionTestData.CreateClient(factory);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory, createProfile: true);
        await WorkoutSessionTestData.AuthenticateAsync(other, member.Email);
        var otherExercises = await other.GetFromJsonAsync<List<WorkoutPersonalRecordExerciseResponse>>(recordExercisesRoute);
        Assert.NotNull(otherExercises);
        Assert.Empty(otherExercises);

        using var hiddenSummary = await other.GetAsync($"{root}/summary");
        using var hiddenRecords = await other.GetAsync($"{analytics}/personal-records");
        using var hiddenProgression = await other.GetAsync($"{analytics}/progression");
        Assert.Equal(HttpStatusCode.NotFound, hiddenSummary.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, hiddenRecords.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, hiddenProgression.StatusCode);
        var hiddenHistory = await other.GetFromJsonAsync<WorkoutSessionHistoryResponse>(historyRoute);
        Assert.NotNull(hiddenHistory);
        Assert.Empty(hiddenHistory.Sessions);
        var hiddenAnalytics = await other.GetFromJsonAsync<WorkoutAnalyticsResponse>($"{analyticsRoute}?fromDate={date}&toDate={date}");
        Assert.Empty(hiddenAnalytics!.Series);
        using var hiddenPlanRecords = await other.GetAsync(scopedRoute);
        Assert.Equal(HttpStatusCode.NotFound, hiddenPlanRecords.StatusCode);
        Assert.Equal(0, hiddenAnalytics.Totals.Workouts);
    }

    [Fact]
    public async Task CancelPausedWorkout_ClosesPauseAndReleasesActiveSlot()
    {
        var clock = new MutableTimeProvider(WorkoutSessionTestData.DefaultUtcNow);
        using var factory = new FitnessPlatformWebApplicationFactory(clock);
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var session = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var root = $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}";
        await AssertConflictAsync(client, $"{root}/resume", session, "WORKOUT_SESSION_INVALID_STATUS");
        clock.Advance(TimeSpan.FromSeconds(18));
        var paused = await TransitionAsync(client, $"{root}/pause", session);
        clock.Advance(TimeSpan.FromSeconds(24));
        await AssertConflictAsync(client, $"{root}/cancel", session, "CONCURRENCY_CONFLICT");
        var cancelled = await TransitionAsync(client, $"{root}/cancel", paused);
        Assert.Equal(WorkoutSessionStatuses.Cancelled, cancelled.Session.Status);
        Assert.Equal(18, cancelled.Session.TotalDurationSeconds);
        Assert.Equal(24, cancelled.Session.TotalPausedSeconds);
        Assert.Null(cancelled.Session.PausedAtUtc);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, cancelled.Session.CancelledAtUtc);
        await AssertConflictAsync(client, $"{root}/cancel", cancelled, "WORKOUT_SESSION_INVALID_STATUS");
        var replacement = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        Assert.NotEqual(cancelled.Session.Id, replacement.Session.Id);
        var history = await client.GetFromJsonAsync<WorkoutSessionHistoryResponse>(
            $"{WorkoutSessionExecutionTestData.Route}/history?status=Cancelled");
        Assert.NotNull(history);
        Assert.Equal(cancelled.Session.Id, Assert.Single(history.Sessions).Id);
        using var invalid = await client.GetAsync($"{WorkoutSessionExecutionTestData.Route}/history?pageNumber=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private static async Task<WorkoutSessionDetailResponse> AddSetAsync(
        HttpClient client, string route, WorkoutSessionDetailResponse session)
    {
        using var response = await client.PostAsJsonAsync($"{route}/sets",
            new AddWorkoutSessionSetRequest { RowVersion = session.Session.RowVersion });
        return await ReadAsync(response, session, HttpStatusCode.Created);
    }

    private static async Task<WorkoutSessionDetailResponse> TransitionAsync(
        HttpClient client, string route, WorkoutSessionDetailResponse session)
    {
        using var response = await client.PostAsJsonAsync(route, MakeRequest(session));
        return await ReadAsync(response, session);
    }

    private static async Task AssertConflictAsync(
        HttpClient client, string route, WorkoutSessionDetailResponse session, string code)
    {
        using var response = await client.PostAsJsonAsync(route, MakeRequest(session));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }

    private static WorkoutSessionConcurrencyRequest MakeRequest(WorkoutSessionDetailResponse session)
    {
        return new WorkoutSessionConcurrencyRequest { RowVersion = session.Session.RowVersion };
    }

    private static async Task<WorkoutSessionDetailResponse> ReadAsync(
        HttpResponseMessage response, WorkoutSessionDetailResponse previous, HttpStatusCode status = HttpStatusCode.OK)
    {
        Assert.Equal(status, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(result);
        Assert.NotEqual(previous.Session.RowVersion, result.Session.RowVersion);
        return result;
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        public void Advance(TimeSpan elapsed) => utcNow += elapsed;
    }
}
