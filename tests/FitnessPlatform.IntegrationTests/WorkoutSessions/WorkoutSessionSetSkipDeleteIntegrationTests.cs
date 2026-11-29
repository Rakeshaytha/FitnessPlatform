using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionSetSkipDeleteIntegrationTests
{
    [Theory]
    [InlineData(null, "original")]
    [InlineData("  equipment unavailable  ", "equipment unavailable")]
    [InlineData("   ", null)]
    public async Task SkipSet_PersistsStatusNotesAndExistingMeasurements(string? notes, string? expectedNotes)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, client);

        using var response = await ChangeAsync(client, session, exerciseId, set.Id, delete: false, notes: notes);
        var updated = await ReadUpdatedAsync(response, session);
        Assert.Equal(1, updated.Session.SkippedSets);
        var skipped = Assert.Single(updated.Exercises.Single(x => x.Id == exerciseId).Sets);
        Assert.Equal(WorkoutSessionSetStatuses.Skipped, skipped.Status);
        Assert.Equal(WorkoutSessionTestData.DefaultUtcNow.UtcDateTime, skipped.SkippedAtUtc);
        Assert.Equal(expectedNotes, skipped.Notes);
        Assert.Null(skipped.CompletedAtUtc);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var saved = Assert.Single(persisted.Exercises.SelectMany(x => x.Sets));
        Assert.Equal(set.Id, saved.Id);
        Assert.Equal(set.SetNumber, saved.SetNumber);
        Assert.Equal(set.SetType, saved.SetType);
        Assert.Equal(set.ActualReps, saved.ActualReps);
        Assert.Equal(set.ActualWeightKg, saved.ActualWeightKg);
        Assert.Equal(expectedNotes, saved.Notes);
        Assert.Equal(skipped.SkippedAtUtc, saved.UpdatedAtUtc);

        using var repeat = await ChangeAsync(client, updated, exerciseId, set.Id, delete: false);
        await AssertErrorAsync(repeat, HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_PENDING");
    }

    [Fact]
    public async Task DeleteSet_RemovesOnlyTargetAndPreservesSiblingNumber()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, first) = await PrepareAsync(factory, client);
        session = await AddAsync(client, session, exerciseId);
        var second = session.Exercises.Single(x => x.Id == exerciseId).Sets.Single(x => x.Id != first.Id);

        using var response = await ChangeAsync(client, session, exerciseId, first.Id, delete: true);
        var updated = await ReadUpdatedAsync(response, session);
        Assert.Equal(1, updated.Session.TotalRecordedSets);
        var remaining = Assert.Single(updated.Exercises.Single(x => x.Id == exerciseId).Sets);
        Assert.Equal(second.Id, remaining.Id);
        Assert.Equal(second.SetNumber, remaining.SetNumber);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(second.Id, Assert.Single(persisted.Exercises.SelectMany(x => x.Sets)).Id);

        using var repeat = await ChangeAsync(client, updated, exerciseId, first.Id, delete: true);
        await AssertErrorAsync(repeat, HttpStatusCode.NotFound, "WORKOUT_SESSION_SET_NOT_FOUND");
    }

    [Theory]
    [InlineData(false, "completed", HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_PENDING")]
    [InlineData(true, "completed", HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_PENDING")]
    [InlineData(true, "skipped", HttpStatusCode.Conflict, "WORKOUT_SESSION_SET_NOT_PENDING")]
    [InlineData(false, "stale", HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT")]
    [InlineData(true, "stale", HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT")]
    [InlineData(true, "invalid rowversion", HttpStatusCode.BadRequest, "INVALID_ROW_VERSION")]
    [InlineData(false, "long notes", HttpStatusCode.BadRequest, "INVALID_WORKOUT_SESSION_SET")]
    [InlineData(true, "wrong exercise", HttpStatusCode.NotFound, "WORKOUT_SESSION_SET_NOT_FOUND")]
    [InlineData(false, "paused", HttpStatusCode.Conflict, "WORKOUT_SESSION_NOT_IN_PROGRESS")]
    public async Task RejectedChange_PreservesSetAndSessionVersion(
        bool delete, string scenario, HttpStatusCode expectedStatus, string code)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, original) = await PrepareAsync(factory, client);
        if (scenario is "completed" or "skipped")
        {
            await WorkoutSessionExecutionTestData.UpdateAsync(factory, session.Session.Id, entity =>
            {
                var set = entity.Exercises.Single(x => x.Id == exerciseId).Sets.Single();
                if (scenario == "completed")
                {
                    set.Status = WorkoutSessionSetStatuses.Completed;
                    set.CompletedAtUtc = entity.UpdatedAtUtc;
                }
                else
                {
                    set.Status = WorkoutSessionSetStatuses.Skipped;
                    set.SkippedAtUtc = entity.UpdatedAtUtc;
                }
            });
        }

        if (scenario == "paused")
        {
            await WorkoutSessionExecutionTestData.SetStatusAsync(
                factory, session.Session.Id, WorkoutSessionStatuses.Paused);
        }

        session = await WorkoutSessionExecutionTestData.GetAsync(client, session.Session.Id);
        var before = Assert.Single(session.Exercises.Single(x => x.Id == exerciseId).Sets);
        var targetExercise = scenario == "wrong exercise"
            ? session.Exercises.Single(x => x.Id != exerciseId).Id
            : exerciseId;
        var token = scenario switch
        {
            "stale" => Convert.ToBase64String(new byte[8]),
            "invalid rowversion" => "invalid",
            _ => session.Session.RowVersion
        };
        var notes = scenario == "long notes" ? new string('x', 1001) : null;

        using var response = await ChangeAsync(client, session, targetExercise, original.Id, delete, token, notes);
        await AssertErrorAsync(response, expectedStatus, code);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var unchanged = Assert.Single(persisted.Exercises.SelectMany(x => x.Sets));
        Assert.Equal(before.Id, unchanged.Id);
        Assert.Equal(before.Status, unchanged.Status);
        Assert.Equal(before.Notes, unchanged.Notes);
        Assert.Equal(before.UpdatedAtUtc, unchanged.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OtherMemberCannotChangeSet(bool delete)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, set) = await PrepareAsync(factory, owner);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory, createProfile: true);
        await WorkoutSessionTestData.AuthenticateAsync(other, member.Email);

        using var response = await ChangeAsync(other, session, exerciseId, set.Id, delete);
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "WORKOUT_SESSION_NOT_FOUND");
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(WorkoutSessionSetStatuses.Pending,
            Assert.Single(persisted.Exercises.SelectMany(x => x.Sets)).Status);
    }

    [Fact]
    public async Task ConcurrentSkipAndDelete_OnlyOneUsesTheSameSessionVersion()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var (session, exerciseId, first) = await PrepareAsync(factory, client);
        session = await AddAsync(client, session, exerciseId);
        var second = session.Exercises.Single(x => x.Id == exerciseId).Sets.Single(x => x.Id != first.Id);

        var skip = ChangeAsync(client, session, exerciseId, first.Id, delete: false);
        var delete = ChangeAsync(client, session, exerciseId, second.Id, delete: true);
        await Task.WhenAll(skip, delete);
        using var skipResponse = await skip;
        using var deleteResponse = await delete;
        var responses = new[] { skipResponse, deleteResponse };
        var winner = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        await AssertErrorAsync(loser, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        var updated = await ReadUpdatedAsync(winner, session);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        var sets = persisted.Exercises.SelectMany(x => x.Sets).ToArray();
        var firstStatus = winner == skipResponse ? WorkoutSessionSetStatuses.Skipped : WorkoutSessionSetStatuses.Pending;
        Assert.Equal(firstStatus, sets.Single(x => x.Id == first.Id).Status);
        Assert.Equal(winner == skipResponse, sets.Any(x => x.Id == second.Id));
    }

    private static async Task<(WorkoutSessionDetailResponse Session, Guid ExerciseId, WorkoutSessionSetResponse Set)>
        PrepareAsync(FitnessPlatformWebApplicationFactory factory, HttpClient client)
    {
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var started = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var exerciseId = started.Exercises.First().Id;
        var active = await WorkoutSessionExecutionTestData.StartExerciseAsync(
            client, started.Session.Id, exerciseId, started.Session.RowVersion);
        var session = await AddAsync(client, active, exerciseId);
        return (session, exerciseId, Assert.Single(session.Exercises.Single(x => x.Id == exerciseId).Sets));
    }

    private static async Task<WorkoutSessionDetailResponse> AddAsync(
        HttpClient client, WorkoutSessionDetailResponse session, Guid exerciseId)
    {
        using var response = await client.PostAsJsonAsync(
            $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises/{exerciseId}/sets",
            new AddWorkoutSessionSetRequest
            {
                RowVersion = session.Session.RowVersion,
                ActualReps = 6,
                ActualWeightKg = 20m,
                Notes = "original"
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(updated);
        return updated;
    }

    private static async Task<HttpResponseMessage> ChangeAsync(
        HttpClient client, WorkoutSessionDetailResponse session, Guid exerciseId, Guid setId,
        bool delete, string? rowVersion = null, string? notes = null)
    {
        var route = $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises/{exerciseId}/sets/{setId}";
        rowVersion ??= session.Session.RowVersion;
        if (!delete)
        {
            return await client.PostAsJsonAsync($"{route}/skip", new SkipWorkoutSessionSetRequest
            {
                RowVersion = rowVersion,
                Notes = notes
            });
        }

        using var request = new HttpRequestMessage(HttpMethod.Delete, route)
        {
            Content = JsonContent.Create(new WorkoutSessionConcurrencyRequest { RowVersion = rowVersion })
        };
        return await client.SendAsync(request);
    }

    private static async Task<WorkoutSessionDetailResponse> ReadUpdatedAsync(
        HttpResponseMessage response, WorkoutSessionDetailResponse previous)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(updated);
        Assert.NotEqual(previous.Session.RowVersion, updated.Session.RowVersion);
        return updated;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }
}
