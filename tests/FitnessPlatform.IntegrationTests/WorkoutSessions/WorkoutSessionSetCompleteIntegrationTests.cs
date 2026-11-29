using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionSetCompleteIntegrationTests
{
    [Theory]
    [InlineData(8, null, null)]
    [InlineData(null, 45, null)]
    [InlineData(null, null, 125)]
    public async Task CompleteSet_PersistsPerformanceAndReturnsUpdatedSession(
        int? reps, int? duration, int? distance)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, original) = await PrepareAsync(factory, client);
        var request = new CompleteWorkoutSessionSetRequest
        {
            RowVersion = session.Session.RowVersion,
            ActualReps = reps,
            ActualDurationSeconds = duration,
            ActualDistanceMeters = distance,
            ActualWeightKg = 20.125m,
            ActualRestSeconds = 60,
            Rpe = 8.5m,
            Notes = "  final set  "
        };

        using var response = await PostAsync(client, session, exerciseId, original.Id, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(result);
        Assert.NotEqual(session.Session.RowVersion, result.Session.RowVersion);
        Assert.Equal(1, result.Session.CompletedSets);
        var exercise = result.Exercises.Single(x => x.Id == exerciseId);
        Assert.Equal(WorkoutSessionExerciseStatuses.InProgress, exercise.Status);
        Assert.Equal(1, exercise.CompletedSets);
        Assert.Equal(0, exercise.PendingSets);
        var returned = Assert.Single(exercise.Sets);
        Assert.Equal(WorkoutSessionSetStatuses.Completed, returned.Status);
        Assert.Equal(original.Id, returned.Id);
        Assert.Equal(WorkoutSessionTestData.DefaultUtcNow.UtcDateTime, returned.CompletedAtUtc);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(result.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var set = Assert.Single(persisted.Exercises.Single(x => x.Id == exerciseId).Sets);
        Assert.Equal(original.Id, set.Id);
        Assert.Equal(original.SetNumber, set.SetNumber);
        Assert.Equal(original.SetType, set.SetType);
        Assert.Equal(original.CreatedAtUtc, set.CreatedAtUtc);
        Assert.Equal(WorkoutSessionSetStatuses.Completed, set.Status);
        Assert.Equal(returned.CompletedAtUtc, set.CompletedAtUtc);
        Assert.Equal(set.CompletedAtUtc, set.UpdatedAtUtc);
        Assert.Null(set.SkippedAtUtc);
        Assert.Equal(request.ActualReps, set.ActualReps);
        Assert.Equal(request.ActualDurationSeconds, set.ActualDurationSeconds);
        Assert.Equal(request.ActualDistanceMeters, set.ActualDistanceMeters);
        Assert.Equal(request.ActualWeightKg, set.ActualWeightKg);
        Assert.Equal(request.ActualRestSeconds, set.ActualRestSeconds);
        Assert.Equal(request.Rpe, set.Rpe);
        Assert.Equal("final set", set.Notes);

        request.RowVersion = result.Session.RowVersion;
        using var repeated = await PostAsync(client, result, exerciseId, set.Id, request);
        await AssertErrorAsync(repeated, HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_PENDING");
        var unchanged = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(result.Session.RowVersion, Convert.ToBase64String(unchanged.RowVersion));
    }

    [Theory]
    [InlineData("no performance", HttpStatusCode.BadRequest, "INVALID_WORKOUT_SESSION_SET")]
    [InlineData("invalid rowversion", HttpStatusCode.BadRequest, "INVALID_ROW_VERSION")]
    [InlineData("stale", HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT")]
    [InlineData("wrong exercise", HttpStatusCode.NotFound, "WORKOUT_SESSION_SET_NOT_FOUND")]
    [InlineData("paused", HttpStatusCode.Conflict, "WORKOUT_SESSION_NOT_IN_PROGRESS")]
    [InlineData("skipped", HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_PENDING")]
    public async Task RejectedCompletion_DoesNotChangeSetOrRowVersion(
        string scenario, HttpStatusCode status, string code)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, original) = await PrepareAsync(factory, client);
        if (scenario == "paused")
        {
            await WorkoutSessionExecutionTestData.SetStatusAsync(
                factory, session.Session.Id, WorkoutSessionStatuses.Paused);
            session = await WorkoutSessionExecutionTestData.GetAsync(client, session.Session.Id);
        }

        if (scenario == "skipped")
        {
            await WorkoutSessionExecutionTestData.UpdateAsync(factory, session.Session.Id, entity =>
            {
                var set = entity.Exercises.Single(x => x.Id == exerciseId).Sets.Single();
                set.Status = WorkoutSessionSetStatuses.Skipped;
                set.SkippedAtUtc = entity.UpdatedAtUtc;
            });
        }

        var request = new CompleteWorkoutSessionSetRequest
        {
            RowVersion = scenario switch
            {
                "invalid rowversion" => "invalid",
                "stale" => Convert.ToBase64String(new byte[8]),
                _ => session.Session.RowVersion
            },
            ActualReps = scenario == "no performance" ? 0 : 10
        };
        var targetExercise = scenario == "wrong exercise"
            ? session.Exercises.Single(x => x.Id != exerciseId).Id
            : exerciseId;

        using var response = await PostAsync(client, session, targetExercise, original.Id, request);
        await AssertErrorAsync(response, status, code);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var set = Assert.Single(persisted.Exercises.SelectMany(x => x.Sets));
        Assert.Equal(scenario == "skipped" ? WorkoutSessionSetStatuses.Skipped : original.Status, set.Status);
        Assert.Null(set.CompletedAtUtc);
        Assert.Equal(original.ActualReps, set.ActualReps);
    }

    [Fact]
    public async Task OtherMemberCannotCompleteSet()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, owner);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory, createProfile: true);
        await WorkoutSessionTestData.AuthenticateAsync(other, member.Email);

        using var response = await PostAsync(other, session, exerciseId, set.Id, new()
        {
            RowVersion = session.Session.RowVersion,
            ActualReps = 10
        });
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "WORKOUT_SESSION_NOT_FOUND");
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(WorkoutSessionSetStatuses.Pending,
            Assert.Single(persisted.Exercises.SelectMany(x => x.Sets)).Status);
    }

    [Fact]
    public async Task ConcurrentCompletions_OnlyOneCommits()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, client);

        var first = PostAsync(client, session, exerciseId, set.Id, new()
        {
            RowVersion = session.Session.RowVersion,
            ActualReps = 6
        });
        var second = PostAsync(client, session, exerciseId, set.Id, new()
        {
            RowVersion = session.Session.RowVersion,
            ActualReps = 8
        });
        await Task.WhenAll(first, second);
        using var firstResponse = await first;
        using var secondResponse = await second;
        var responses = new[] { firstResponse, secondResponse };
        var winner = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        await AssertErrorAsync(loser, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");

        var result = await winner.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(result);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(result.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var completed = Assert.Single(persisted.Exercises.SelectMany(x => x.Sets));
        Assert.Equal(WorkoutSessionSetStatuses.Completed, completed.Status);
        Assert.Equal(winner == firstResponse ? 6 : 8, completed.ActualReps);
    }

    private static async Task<(WorkoutSessionDetailResponse Session, Guid ExerciseId, WorkoutSessionSetResponse Set)>
        PrepareAsync(FitnessPlatformWebApplicationFactory factory, HttpClient client)
    {
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var initial = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var exerciseId = initial.Exercises.First().Id;
        var active = await WorkoutSessionExecutionTestData.StartExerciseAsync(
            client, initial.Session.Id, exerciseId, initial.Session.RowVersion);
        using var response = await client.PostAsJsonAsync(
            $"{WorkoutSessionExecutionTestData.Route}/{initial.Session.Id}/exercises/{exerciseId}/sets",
            new AddWorkoutSessionSetRequest
            {
                RowVersion = active.Session.RowVersion,
                SetType = WorkoutSessionSetTypes.Warmup,
                Notes = "initial"
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(session);
        return (session, exerciseId, Assert.Single(session.Exercises.Single(x => x.Id == exerciseId).Sets));
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, WorkoutSessionDetailResponse session, Guid exerciseId, Guid setId,
        CompleteWorkoutSessionSetRequest request)
    {
        return client.PostAsJsonAsync(
            $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises/{exerciseId}/sets/{setId}/complete",
            request);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }
}
