using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionSetUpdateIntegrationTests
{
    [Theory]
    [InlineData(WorkoutSessionSetStatuses.Pending)]
    [InlineData(WorkoutSessionSetStatuses.Completed)]
    public async Task Put_ReplacesEditableFieldsAndPreservesLifecycle(string status)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, client, status);
        var request = new UpdateWorkoutSessionSetRequest
        {
            RowVersion = session.Session.RowVersion,
            SetType = WorkoutSessionSetTypes.Drop,
            ActualReps = 12,
            ActualWeightKg = 21.125m,
            ActualDurationSeconds = 30,
            ActualDistanceMeters = 3.25m,
            Rpe = 7.5m,
            Notes = "  adjusted  "
        };

        using var response = await PutAsync(client, session, exerciseId, set.Id, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(updated);
        Assert.NotEqual(session.Session.RowVersion, updated.Session.RowVersion);

        var returned = Assert.Single(updated.Exercises.Single(x => x.Id == exerciseId).Sets);
        Assert.Equal(set.Id, returned.Id);
        Assert.Equal(set.Status, returned.Status);
        Assert.Equal(12, returned.ActualReps);
        Assert.Null(returned.ActualRestSeconds);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        var saved = Assert.Single(persisted.Exercises.Single(x => x.Id == exerciseId).Sets);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(set.Id, saved.Id);
        Assert.Equal(set.SetNumber, saved.SetNumber);
        Assert.Equal(set.Status, saved.Status);
        Assert.Equal(set.CompletedAtUtc, saved.CompletedAtUtc);
        Assert.Equal(set.CreatedAtUtc, saved.CreatedAtUtc);
        Assert.Equal(WorkoutSessionTestData.DefaultUtcNow.UtcDateTime, saved.UpdatedAtUtc);
        Assert.Equal(request.SetType, saved.SetType);
        Assert.Equal(request.ActualReps, saved.ActualReps);
        Assert.Equal(request.ActualWeightKg, saved.ActualWeightKg);
        Assert.Equal(request.ActualDurationSeconds, saved.ActualDurationSeconds);
        Assert.Equal(request.ActualDistanceMeters, saved.ActualDistanceMeters);
        Assert.Null(saved.ActualRestSeconds);
        Assert.Equal(request.Rpe, saved.Rpe);
        Assert.Equal("adjusted", saved.Notes);
    }

    [Theory]
    [InlineData("skipped", HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_EDITABLE")]
    [InlineData("completed without performance", HttpStatusCode.BadRequest, "INVALID_WORKOUT_SESSION_SET")]
    [InlineData("invalid type", HttpStatusCode.BadRequest, "INVALID_WORKOUT_SESSION_SET")]
    [InlineData("stale", HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT")]
    [InlineData("missing set", HttpStatusCode.NotFound, "WORKOUT_SESSION_SET_NOT_FOUND")]
    [InlineData("wrong exercise", HttpStatusCode.NotFound, "WORKOUT_SESSION_SET_NOT_FOUND")]
    [InlineData("paused", HttpStatusCode.Conflict, "WORKOUT_SESSION_NOT_IN_PROGRESS")]
    public async Task RejectedPut_PreservesSetAndSessionVersion(
        string scenario, HttpStatusCode status, string code)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var initialStatus = scenario switch
        {
            "skipped" => WorkoutSessionSetStatuses.Skipped,
            "completed without performance" => WorkoutSessionSetStatuses.Completed,
            _ => WorkoutSessionSetStatuses.Pending
        };
        var (session, exerciseId, set) = await PrepareAsync(factory, client, initialStatus);
        if (scenario == "paused")
        {
            await WorkoutSessionExecutionTestData.SetStatusAsync(
                factory, session.Session.Id, WorkoutSessionStatuses.Paused);
            session = await WorkoutSessionExecutionTestData.GetAsync(client, session.Session.Id);
        }

        var request = new UpdateWorkoutSessionSetRequest
        {
            RowVersion = scenario == "stale" ? Convert.ToBase64String(new byte[8]) : session.Session.RowVersion,
            SetType = scenario == "invalid type" ? "invalid" : WorkoutSessionSetTypes.Working,
            ActualReps = scenario == "completed without performance" ? null : 10
        };
        var targetExercise = scenario == "wrong exercise"
            ? session.Exercises.Single(x => x.Id != exerciseId).Id
            : exerciseId;
        using var response = await PutAsync(client, session, targetExercise,
            scenario == "missing set" ? Guid.NewGuid() : set.Id, request);

        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var unchanged = Assert.Single(persisted.Exercises.SelectMany(x => x.Sets));
        Assert.Equal(set.Id, unchanged.Id);
        Assert.Equal(set.Status, unchanged.Status);
        Assert.Equal(set.ActualReps, unchanged.ActualReps);
        Assert.Equal(set.Notes, unchanged.Notes);
    }

    [Fact]
    public async Task ConcurrentPuts_OnlyOneCanUseTheSameSessionVersion()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, client, WorkoutSessionSetStatuses.Pending);

        var first = PutAsync(client, session, exerciseId, set.Id, new()
        {
            RowVersion = session.Session.RowVersion,
            SetType = WorkoutSessionSetTypes.Working,
            ActualReps = 10
        });
        var second = PutAsync(client, session, exerciseId, set.Id, new()
        {
            RowVersion = session.Session.RowVersion,
            SetType = WorkoutSessionSetTypes.Working,
            ActualReps = 12
        });
        await Task.WhenAll(first, second);
        using var firstResponse = await first;
        using var secondResponse = await second;
        var responses = new[] { firstResponse, secondResponse };
        var success = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        var conflict = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        using var json = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        Assert.Equal("CONCURRENCY_CONFLICT", json.RootElement.GetProperty("code").GetString());

        var updated = await success.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(updated);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(success == firstResponse ? 10 : 12,
            Assert.Single(persisted.Exercises.SelectMany(x => x.Sets)).ActualReps);
    }

    [Fact]
    public async Task OtherMemberCannotUpdateSet()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, owner, WorkoutSessionSetStatuses.Pending);
        var otherMember = await WorkoutSessionTestData.CreateMemberAsync(factory, createProfile: true);
        await WorkoutSessionTestData.AuthenticateAsync(other, otherMember.Email);

        using var response = await PutAsync(other, session, exerciseId, set.Id, new()
        {
            RowVersion = session.Session.RowVersion,
            SetType = WorkoutSessionSetTypes.Working,
            ActualReps = 99
        });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(set.ActualReps, Assert.Single(persisted.Exercises.SelectMany(x => x.Sets)).ActualReps);
    }

    private static async Task<(WorkoutSessionDetailResponse Session, Guid ExerciseId, WorkoutSessionSet Set)>
        PrepareAsync(FitnessPlatformWebApplicationFactory factory, HttpClient client, string status)
    {
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var initial = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var exerciseId = initial.Exercises.First().Id;
        var session = await WorkoutSessionExecutionTestData.StartExerciseAsync(
            client, initial.Session.Id, exerciseId, initial.Session.RowVersion);
        var seedTime = session.Session.StartedAtUtc.AddMinutes(-1);
        var set = new WorkoutSessionSet
        {
            SetNumber = 1,
            Status = status,
            ActualReps = 5,
            ActualRestSeconds = 60,
            Notes = "original",
            CreatedAtUtc = seedTime,
            UpdatedAtUtc = seedTime,
            CompletedAtUtc = status == WorkoutSessionSetStatuses.Completed ? seedTime : null,
            SkippedAtUtc = status == WorkoutSessionSetStatuses.Skipped ? seedTime : null
        };

        await WorkoutSessionExecutionTestData.UpdateAsync(factory, session.Session.Id,
            entity => entity.Exercises.Single(x => x.Id == exerciseId).Sets.Add(set));
        return (session, exerciseId, set);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, WorkoutSessionDetailResponse session,
        Guid exerciseId, Guid setId, UpdateWorkoutSessionSetRequest request)
    {
        return client.PutAsJsonAsync(
            $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises/{exerciseId}/sets/{setId}",
            request);
    }
}
