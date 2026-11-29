using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionExerciseNotesIntegrationTests
{
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "   ")]
    public async Task UpdateNotes_StoresTrimmedTextAndCanClearIt(bool startExercise, string? clearValue)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var initial = await StartAsync(factory, client);
        var exerciseId = initial.Exercises.First().Id;
        if (startExercise)
        {
            initial = await WorkoutSessionExecutionTestData.StartExerciseAsync(
                client, initial.Session.Id, exerciseId, initial.Session.RowVersion);
        }

        var original = initial.Exercises.Single(x => x.Id == exerciseId);
        using var save = await PutAsync(client, initial, exerciseId, "  Slow eccentric  ");
        var updated = await ReadUpdatedAsync(save, initial);
        var exercise = updated.Exercises.Single(x => x.Id == exerciseId);
        Assert.Equal("Slow eccentric", exercise.Notes);
        Assert.Equal(original.PlannedNotes, exercise.PlannedNotes);
        Assert.Equal(original.Status, exercise.Status);
        Assert.Equal(original.StartedAtUtc, exercise.StartedAtUtc);
        Assert.Equal(WorkoutSessionTestData.DefaultUtcNow.UtcDateTime, exercise.UpdatedAtUtc);
        Assert.Empty(exercise.Sets);
        Assert.Null(updated.Exercises.Single(x => x.Id != exerciseId).Notes);

        var afterSave = await WorkoutSessionExecutionTestData.LoadAsync(factory, initial.Session.Id);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(afterSave.RowVersion));
        Assert.Equal("Slow eccentric", afterSave.Exercises.Single(x => x.Id == exerciseId).Notes);

        using var clear = await PutAsync(client, updated, exerciseId, clearValue);
        var cleared = await ReadUpdatedAsync(clear, updated);
        Assert.Null(cleared.Exercises.Single(x => x.Id == exerciseId).Notes);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, initial.Session.Id);
        Assert.Equal(cleared.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Null(persisted.Exercises.Single(x => x.Id == exerciseId).Notes);
    }

    [Theory]
    [InlineData("long notes", HttpStatusCode.BadRequest, "INVALID_WORKOUT_SESSION_EXERCISE_NOTES")]
    [InlineData("invalid version", HttpStatusCode.BadRequest, "INVALID_ROW_VERSION")]
    [InlineData("stale", HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT")]
    [InlineData("missing exercise", HttpStatusCode.NotFound, "WORKOUT_SESSION_EXERCISE_NOT_FOUND")]
    [InlineData("paused", HttpStatusCode.Conflict, "WORKOUT_SESSION_NOT_IN_PROGRESS")]
    [InlineData("cancelled", HttpStatusCode.Conflict, "WORKOUT_SESSION_NOT_IN_PROGRESS")]
    [InlineData("completed", HttpStatusCode.Conflict, "WORKOUT_SESSION_EXERCISE_NOT_EDITABLE")]
    [InlineData("skipped", HttpStatusCode.Conflict, "WORKOUT_SESSION_EXERCISE_NOT_EDITABLE")]
    public async Task RejectedUpdate_PreservesNotesAndSessionVersion(string scenario, HttpStatusCode status, string code)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var initial = await StartAsync(factory, client);
        var exerciseId = initial.Exercises.First().Id;
        using var save = await PutAsync(client, initial, exerciseId, "Original");
        var session = await ReadUpdatedAsync(save, initial);

        if (scenario is "paused" or "cancelled")
        {
            await WorkoutSessionExecutionTestData.SetStatusAsync(factory, session.Session.Id,
                scenario == "paused" ? WorkoutSessionStatuses.Paused : WorkoutSessionStatuses.Cancelled);
        }

        if (scenario is "completed" or "skipped")
        {
            await WorkoutSessionExecutionTestData.UpdateAsync(factory, session.Session.Id, entity =>
            {
                var exercise = entity.Exercises.Single(x => x.Id == exerciseId);
                if (scenario == "completed")
                {
                    exercise.Status = WorkoutSessionExerciseStatuses.Completed;
                    exercise.StartedAtUtc = entity.StartedAtUtc;
                    exercise.CompletedAtUtc = entity.UpdatedAtUtc;
                }
                else
                {
                    exercise.Status = WorkoutSessionExerciseStatuses.Skipped;
                    exercise.SkippedAtUtc = entity.UpdatedAtUtc;
                }
            });
        }

        session = await WorkoutSessionExecutionTestData.GetAsync(client, session.Session.Id);
        var token = scenario switch
        {
            "invalid version" => "invalid",
            "stale" => initial.Session.RowVersion,
            _ => session.Session.RowVersion
        };
        using var response = await PutAsync(client, session,
            scenario == "missing exercise" ? Guid.NewGuid() : exerciseId,
            scenario == "long notes" ? new string('x', 1001) : "replacement", token);

        await AssertErrorAsync(response, status, code);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal("Original", persisted.Exercises.Single(x => x.Id == exerciseId).Notes);
    }

    [Fact]
    public async Task OtherMemberCannotUpdateNotes()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var session = await StartAsync(factory, owner);
        var member = await WorkoutSessionTestData.CreateMemberAsync(factory, createProfile: true);
        await WorkoutSessionTestData.AuthenticateAsync(other, member.Email);
        var exerciseId = session.Exercises.First().Id;

        using var response = await PutAsync(other, session, exerciseId, "Not the owner");
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "WORKOUT_SESSION_NOT_FOUND");
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(session.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Null(persisted.Exercises.Single(x => x.Id == exerciseId).Notes);
    }

    [Fact]
    public async Task ConcurrentUpdatesToDifferentExercises_OnlyOneUsesTheSameSessionVersion()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var session = await StartAsync(factory, client);
        var first = session.Exercises.First().Id;
        var second = session.Exercises.Last().Id;
        Assert.NotEqual(first, second);

        var firstTask = PutAsync(client, session, first, "first");
        var secondTask = PutAsync(client, session, second, "second");
        await Task.WhenAll(firstTask, secondTask);
        using var firstResponse = await firstTask;
        using var secondResponse = await secondTask;
        var responses = new[] { firstResponse, secondResponse };
        var winner = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        await AssertErrorAsync(loser, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        var updated = await ReadUpdatedAsync(winner, session);

        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, session.Session.Id);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(winner == firstResponse ? "first" : null, persisted.Exercises.Single(x => x.Id == first).Notes);
        Assert.Equal(winner == secondResponse ? "second" : null, persisted.Exercises.Single(x => x.Id == second).Notes);
    }

    private static async Task<WorkoutSessionDetailResponse> StartAsync(
        FitnessPlatformWebApplicationFactory factory, HttpClient client)
    {
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        return await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
    }

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client, WorkoutSessionDetailResponse session, Guid exerciseId, string? notes, string? token = null)
    {
        return client.PutAsJsonAsync(
            $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises/{exerciseId}/notes",
            new UpdateWorkoutSessionExerciseNotesRequest { RowVersion = token ?? session.Session.RowVersion, Notes = notes });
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
