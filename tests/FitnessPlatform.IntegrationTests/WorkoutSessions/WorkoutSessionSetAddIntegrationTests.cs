using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionSetAddIntegrationTests
{
    [Fact]
    public async Task AddSet_PersistsMeasurementsAndRefreshesSessionVersion()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client);
        var exercise = active.Exercises.First();
        var request = new AddWorkoutSessionSetRequest
        {
            RowVersion = active.Session.RowVersion,
            SetType = WorkoutSessionSetTypes.Warmup,
            ActualReps = 8,
            ActualWeightKg = 42.125m,
            ActualDurationSeconds = 31,
            ActualDistanceMeters = 12.25m,
            ActualRestSeconds = 45,
            Rpe = 7.5m,
            Notes = "  controlled tempo  "
        };

        using var response = await PostAsync(client, active, exercise.Id, request);
        var updated = await ReadCreatedAsync(response, active);
        var set = Assert.Single(updated.Exercises.Single(x => x.Id == exercise.Id).Sets);
        Assert.NotEqual(Guid.Empty, set.Id);
        Assert.Equal(exercise.Id, set.WorkoutSessionExerciseId);
        Assert.Equal(1, set.SetNumber);
        Assert.Equal(WorkoutSessionSetTypes.Warmup, set.SetType);
        Assert.Equal(WorkoutSessionSetStatuses.Pending, set.Status);
        Assert.Equal(8, set.ActualReps);
        Assert.Equal(42.125m, set.ActualWeightKg);
        Assert.Equal(31, set.ActualDurationSeconds);
        Assert.Equal(12.25m, set.ActualDistanceMeters);
        Assert.Equal(45, set.ActualRestSeconds);
        Assert.Equal(7.5m, set.Rpe);
        Assert.Equal("controlled tempo", set.Notes);
        Assert.Null(set.CompletedAtUtc);
        Assert.Null(set.SkippedAtUtc);
        Assert.Equal(WorkoutSessionTestData.DefaultUtcNow.UtcDateTime, set.CreatedAtUtc);
        Assert.Equal(set.CreatedAtUtc, set.UpdatedAtUtc);

        var refreshed = await WorkoutSessionExecutionTestData.GetAsync(client, active.Session.Id);
        Assert.Equal(updated.Session.RowVersion, refreshed.Session.RowVersion);
        var persisted = Assert.Single(refreshed.Exercises.Single(x => x.Id == exercise.Id).Sets);
        Assert.Equal(set.Id, persisted.Id);
        Assert.Equal(set.SetNumber, persisted.SetNumber);
        Assert.Equal(set.SetType, persisted.SetType);
        Assert.Equal(set.Status, persisted.Status);
        Assert.Equal(set.ActualReps, persisted.ActualReps);
        Assert.Equal(set.ActualWeightKg, persisted.ActualWeightKg);
        Assert.Equal(set.ActualDurationSeconds, persisted.ActualDurationSeconds);
        Assert.Equal(set.ActualDistanceMeters, persisted.ActualDistanceMeters);
        Assert.Equal(set.ActualRestSeconds, persisted.ActualRestSeconds);
        Assert.Equal(set.Rpe, persisted.Rpe);
        Assert.Equal(set.Notes, persisted.Notes);
        Assert.Equal(set.CreatedAtUtc, persisted.CreatedAtUtc);
        Assert.Equal(set.UpdatedAtUtc, persisted.UpdatedAtUtc);
    }

    [Fact]
    public async Task AddSet_UsesHighestNumberAndAllowsSetsBeyondPlan()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client);
        var exercise = active.Exercises.First();
        var existingNumber = exercise.PlannedSets + 3;
        await WorkoutSessionExecutionTestData.UpdateAsync(factory, active.Session.Id, session =>
        {
            var target = session.Exercises.Single(x => x.Id == exercise.Id);
            target.Sets.Add(new WorkoutSessionSet
            {
                SetNumber = existingNumber,
                CreatedAtUtc = session.UpdatedAtUtc,
                UpdatedAtUtc = session.UpdatedAtUtc
            });
        });

        using var response = await PostAsync(client, active, exercise.Id, new()
        {
            RowVersion = active.Session.RowVersion,
            Notes = "   "
        });
        var updated = await ReadCreatedAsync(response, active);
        var sets = updated.Exercises.Single(x => x.Id == exercise.Id).Sets;
        Assert.Equal(new[] { existingNumber, existingNumber + 1 }, sets.Select(x => x.SetNumber));
        var added = sets.Last();
        Assert.Equal(WorkoutSessionSetTypes.Working, added.SetType);
        Assert.Null(added.Notes);
        Assert.Null(added.ActualReps);
        Assert.Null(added.ActualWeightKg);
        Assert.Null(added.ActualDurationSeconds);
        Assert.Null(added.ActualDistanceMeters);
        Assert.Null(added.ActualRestSeconds);
        Assert.Null(added.Rpe);
    }

    [Theory]
    [InlineData("rowversion", "INVALID_ROW_VERSION")]
    [InlineData("type", "INVALID_WORKOUT_SESSION_SET")]
    [InlineData("reps", "INVALID_WORKOUT_SESSION_SET")]
    [InlineData("precision", "INVALID_WORKOUT_SESSION_SET")]
    [InlineData("notes", "INVALID_WORKOUT_SESSION_SET")]
    public async Task InvalidRequest_LeavesSessionUnchanged(string field, string code)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client);
        var request = new AddWorkoutSessionSetRequest { RowVersion = active.Session.RowVersion };
        switch (field)
        {
            case "rowversion": request.RowVersion = "invalid"; break;
            case "type": request.SetType = "unknown"; break;
            case "reps": request.ActualReps = -1; break;
            case "precision": request.ActualWeightKg = 1.0001m; break;
            case "notes": request.Notes = new string('x', 1001); break;
        }

        using var response = await PostAsync(client, active, active.Exercises.First().Id, request);
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, code);
        await AssertUnchangedAsync(factory, active);
    }

    [Theory]
    [InlineData("anonymous", HttpStatusCode.Unauthorized)]
    [InlineData("trainer", HttpStatusCode.Forbidden)]
    [InlineData("other member", HttpStatusCode.NotFound)]
    [InlineData("missing profile", HttpStatusCode.NotFound)]
    public async Task AccessDenied_LeavesSessionUnchanged(string caller, HttpStatusCode status)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var restricted = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, owner);

        if (caller != "anonymous")
        {
            var email = caller == "trainer"
                ? (await WorkoutSessionTestData.CreateTrainerAsync(factory)).Email
                : (await WorkoutSessionTestData.CreateMemberAsync(
                    factory, createProfile: caller != "missing profile")).Email;
            await WorkoutSessionTestData.AuthenticateAsync(restricted, email);
        }

        using var response = await PostAsync(restricted, active, active.Exercises.First().Id);
        Assert.Equal(status, response.StatusCode);
        await AssertUnchangedAsync(factory, active);
    }

    [Fact]
    public async Task ExerciseFromAnotherSession_ReturnsNotFound()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var owner = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, owner);
        var unrelated = await StartExerciseAsync(factory, other);

        using var response = await PostAsync(owner, active, unrelated.Exercises.First().Id);
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "WORKOUT_SESSION_EXERCISE_NOT_FOUND");
        await AssertUnchangedAsync(factory, active);
        await AssertUnchangedAsync(factory, unrelated);
    }

    [Theory]
    [InlineData(WorkoutSessionStatuses.Paused)]
    [InlineData(WorkoutSessionStatuses.Cancelled)]
    public async Task InactiveSession_RejectsSet(string status)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client);
        await WorkoutSessionExecutionTestData.SetStatusAsync(factory, active.Session.Id, status);
        var inactive = await WorkoutSessionExecutionTestData.GetAsync(client, active.Session.Id);

        using var response = await PostAsync(client, inactive, active.Exercises.First().Id);
        await AssertErrorAsync(response, HttpStatusCode.Conflict, "WORKOUT_SESSION_NOT_IN_PROGRESS");
        await AssertUnchangedAsync(factory, inactive);
    }

    [Fact]
    public async Task PendingExercise_RejectsSet()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client);
        var pending = Assert.Single(active.Exercises, x => x.Status == WorkoutSessionExerciseStatuses.Pending);

        using var response = await PostAsync(client, active, pending.Id);
        await AssertErrorAsync(response, HttpStatusCode.Conflict, "WORKOUT_SESSION_EXERCISE_NOT_IN_PROGRESS");
        await AssertUnchangedAsync(factory, active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentAdds_CommitOneWriteAndAllowRetry(bool differentExercises)
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client, allowIndependentExercises: differentExercises);
        var first = active.Exercises.First().Id;
        var second = differentExercises ? active.Exercises.Last().Id : first;
        if (differentExercises)
        {
            active = await WorkoutSessionExecutionTestData.StartExerciseAsync(
                client, active.Session.Id, second, active.Session.RowVersion);
        }

        var firstRequest = PostAsync(client, active, first);
        var secondRequest = PostAsync(client, active, second);
        await Task.WhenAll(firstRequest, secondRequest);
        using var firstResponse = await firstRequest;
        using var secondResponse = await secondRequest;
        var responses = new[] { firstResponse, secondResponse };
        var winner = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Created);
        var loser = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        await AssertErrorAsync(loser, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        var updated = await ReadCreatedAsync(winner, active);
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, active.Session.Id);
        var committed = Assert.Single(persisted.Exercises.SelectMany(x => x.Sets));
        Assert.Equal(1, committed.SetNumber);
        Assert.Equal(updated.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));

        var retryTarget = loser == firstResponse ? first : second;
        using var stale = await PostAsync(client, active, retryTarget);
        await AssertErrorAsync(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");

        using var retry = await PostAsync(client, updated, retryTarget);
        var retried = await ReadCreatedAsync(retry, updated);
        Assert.Equal(2, retried.Exercises.SelectMany(x => x.Sets).Count());
        var target = retried.Exercises.Single(x => x.Id == retryTarget);
        Assert.Equal(differentExercises ? 1 : 2, target.Sets.Max(x => x.SetNumber));
    }

    [Fact]
    public async Task FailureAfterSave_RollsBackSetAndSessionVersion()
    {
        var interceptor = new SetSaveFailureInterceptor();
        using var factory = new FitnessPlatformWebApplicationFactory(
            interceptor, new WorkoutSessionTestTimeProvider(WorkoutSessionTestData.DefaultUtcNow));
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var active = await StartExerciseAsync(factory, client);
        var exerciseId = active.Exercises.First().Id;

        using var failed = await PostAsync(client, active, exerciseId);
        await AssertErrorAsync(failed, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        Assert.Equal(IsolationLevel.Serializable, interceptor.Isolation);
        await AssertUnchangedAsync(factory, active);

        using var retry = await PostAsync(client, active, exerciseId);
        var updated = await ReadCreatedAsync(retry, active);
        var set = Assert.Single(updated.Exercises.Single(x => x.Id == exerciseId).Sets);
        Assert.Equal(1, set.SetNumber);
    }

    private sealed class SetSaveFailureInterceptor : SaveChangesInterceptor
    {
        public IsolationLevel? Isolation { get; private set; }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            var db = eventData.Context;
            var transaction = db?.Database.CurrentTransaction;
            if (Isolation is null && result > 0 && transaction is not null &&
                db!.ChangeTracker.Entries<WorkoutSessionSet>().Any())
            {
                Isolation = transaction.GetDbTransaction().IsolationLevel;
                throw new DbUpdateConcurrencyException("Simulated failure after inserting the workout set.");
            }

            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static async Task<WorkoutSessionDetailResponse> StartExerciseAsync(
        FitnessPlatformWebApplicationFactory factory, HttpClient client, bool allowIndependentExercises = false)
    {
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        var session = await WorkoutSessionExecutionTestData.StartAsync(client, fixture, allowIndependentExercises: allowIndependentExercises);
        return await WorkoutSessionExecutionTestData.StartExerciseAsync(
            client, session.Session.Id, session.Exercises.First().Id, session.Session.RowVersion);
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, WorkoutSessionDetailResponse session, Guid exerciseId,
        AddWorkoutSessionSetRequest? request = null)
    {
        return client.PostAsJsonAsync(
            $"{WorkoutSessionExecutionTestData.Route}/{session.Session.Id}/exercises/{exerciseId}/sets",
            request ?? new AddWorkoutSessionSetRequest { RowVersion = session.Session.RowVersion });
    }

    private static async Task<WorkoutSessionDetailResponse> ReadCreatedAsync(
        HttpResponseMessage response, WorkoutSessionDetailResponse previous)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            $"{WorkoutSessionExecutionTestData.Route}/{previous.Session.Id}",
            response.Headers.Location?.OriginalString);
        var body = await response.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        Assert.NotNull(body);
        Assert.Equal(previous.Session.Id, body.Session.Id);
        Assert.NotEqual(previous.Session.RowVersion, body.Session.RowVersion);
        return body;
    }

    private static async Task AssertErrorAsync(
        HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }

    private static async Task AssertUnchangedAsync(
        FitnessPlatformWebApplicationFactory factory, WorkoutSessionDetailResponse previous)
    {
        var persisted = await WorkoutSessionExecutionTestData.LoadAsync(factory, previous.Session.Id);
        Assert.Equal(previous.Session.RowVersion, Convert.ToBase64String(persisted.RowVersion));
        Assert.Equal(previous.Session.UpdatedAtUtc, persisted.UpdatedAtUtc);
        Assert.All(persisted.Exercises, x => Assert.Empty(x.Sets));
    }
}
