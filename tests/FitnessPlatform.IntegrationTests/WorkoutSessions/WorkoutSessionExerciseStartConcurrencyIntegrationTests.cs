using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class
    WorkoutSessionExerciseStartConcurrencyIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StaleRowVersion_ReturnsConcurrencyConflict(
        bool repeatSameExercise)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var exercises = initial.Exercises
            .OrderBy(x => x.ExerciseOrder)
            .ToArray();

        var first = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                exercises[0].Id,
                initial.Session.RowVersion);

        var target = repeatSameExercise
            ? exercises[0]
            : exercises[1];

        using var response = await PostStartAsync(
            client,
            initial.Session.Id,
            target.Id,
            initial.Session.RowVersion);

        await AssertConcurrencyConflictAsync(response);

        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, initial.Session.Id);

        Assert.Equal(
            first.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            first.Session.UpdatedAtUtc,
            persisted.UpdatedAtUtc);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            persisted.Status);

        var startedExercise = Assert.Single(
            persisted.Exercises,
            x => x.Id == exercises[0].Id);

        var pendingExercise = Assert.Single(
            persisted.Exercises,
            x => x.Id == exercises[1].Id);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            startedExercise.Status);

        Assert.Equal(
            first.Exercises.Single(
                x => x.Id == exercises[0].Id).StartedAtUtc,
            startedExercise.StartedAtUtc);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.Pending,
            pendingExercise.Status);

        Assert.Null(pendingExercise.StartedAtUtc);

        Assert.All(
            persisted.Exercises,
            x => Assert.Empty(x.Sets));
    }

    [Fact]
    public async Task RefreshAfterConflict_AllowsSuccessfulRetry()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture, allowIndependentExercises: true);

        var exercises = initial.Exercises
            .OrderBy(x => x.ExerciseOrder)
            .ToArray();

        var first = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                exercises[0].Id,
                initial.Session.RowVersion);

        using var conflict = await PostStartAsync(
            client,
            initial.Session.Id,
            exercises[1].Id,
            initial.Session.RowVersion);

        await AssertConcurrencyConflictAsync(conflict);

        var refreshed = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        Assert.Equal(
            first.Session.RowVersion,
            refreshed.Session.RowVersion);

        var retried = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                refreshed.Session.Id,
                exercises[1].Id,
                refreshed.Session.RowVersion);

        Assert.Equal(
            2,
            retried.Session.InProgressExercises);

        Assert.Equal(
            0,
            retried.Session.PendingExercises);

        Assert.NotEqual(
            initial.Session.RowVersion,
            retried.Session.RowVersion);

        Assert.NotEqual(
            first.Session.RowVersion,
            retried.Session.RowVersion);

        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, initial.Session.Id);

        Assert.Equal(
            retried.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.All(persisted.Exercises, exercise =>
        {
            Assert.Equal(
                WorkoutSessionExerciseStatuses.InProgress,
                exercise.Status);

            Assert.NotNull(exercise.StartedAtUtc);
            Assert.Empty(exercise.Sets);
        });
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public async Task ConcurrentSameExerciseRequests_OnlyOneSucceeds(
        int requestCount)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises.First();

        var requests = Enumerable
            .Range(0, requestCount)
            .Select(_ => PostStartAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion))
            .ToArray();

        var responses = await Task.WhenAll(requests);

        try
        {
            var success = Assert.Single(
                responses,
                x => x.StatusCode == HttpStatusCode.OK);

            var result = await success.Content
                .ReadFromJsonAsync<WorkoutSessionDetailResponse>();

            Assert.NotNull(result);

            Assert.Equal(
                requestCount - 1,
                responses.Count(
                    x => x.StatusCode ==
                        HttpStatusCode.Conflict));

            foreach (var response in responses.Where(
                x => x.StatusCode != HttpStatusCode.OK))
            {
                await AssertConcurrencyConflictAsync(response);
            }

            Assert.NotEqual(
                initial.Session.RowVersion,
                result.Session.RowVersion);

            Assert.Equal(
                1,
                result.Session.InProgressExercises);

            Assert.Equal(
                1,
                result.Session.PendingExercises);

            var persisted =
                await WorkoutSessionExecutionTestData.LoadAsync(
                    factory,
                    initial.Session.Id);

            Assert.Equal(
                result.Session.RowVersion,
                Convert.ToBase64String(
                    persisted.RowVersion));

            Assert.Equal(
                2,
                persisted.Exercises.Count);

            var started = Assert.Single(
                persisted.Exercises,
                x => x.Status ==
                    WorkoutSessionExerciseStatuses.InProgress);

            Assert.Equal(target.Id, started.Id);

            Assert.Equal(
                WorkoutSessionTestData.DefaultUtcNow.UtcDateTime,
                started.StartedAtUtc);

            var pending = Assert.Single(
                persisted.Exercises,
                x => x.Status ==
                    WorkoutSessionExerciseStatuses.Pending);

            Assert.Null(pending.StartedAtUtc);

            Assert.All(
                persisted.Exercises,
                x => Assert.Empty(x.Sets));

            Assert.Equal(
                1,
                await WorkoutSessionTestData.CountSessionsAsync(
                    factory,
                    fixture.Member.ProfileId));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task ConcurrentDifferentExercises_SameRowVersion_OnlyOneSucceeds()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture, allowIndependentExercises: true);

        var exercises = initial.Exercises
            .OrderBy(x => x.ExerciseOrder)
            .ToArray();

        var responses = await Task.WhenAll(
            PostStartAsync(
                client,
                initial.Session.Id,
                exercises[0].Id,
                initial.Session.RowVersion),

            PostStartAsync(
                client,
                initial.Session.Id,
                exercises[1].Id,
                initial.Session.RowVersion));

        try
        {
            var success = Assert.Single(
                responses,
                x => x.StatusCode == HttpStatusCode.OK);

            var conflict = Assert.Single(
                responses,
                x => x.StatusCode == HttpStatusCode.Conflict);

            await AssertConcurrencyConflictAsync(conflict);

            var result = await success.Content
                .ReadFromJsonAsync<WorkoutSessionDetailResponse>();

            Assert.NotNull(result);

            var winnerIndex =
                Array.IndexOf(responses, success);

            var winnerId = exercises[winnerIndex].Id;

            var loserId =
                exercises[1 - winnerIndex].Id;

            Assert.Equal(
                1,
                result.Session.InProgressExercises);

            Assert.Equal(
                1,
                result.Session.PendingExercises);

            var persisted =
                await WorkoutSessionExecutionTestData.LoadAsync(
                    factory,
                    initial.Session.Id);

            Assert.Equal(
                result.Session.RowVersion,
                Convert.ToBase64String(
                    persisted.RowVersion));

            var winner = Assert.Single(
                persisted.Exercises,
                x => x.Id == winnerId);

            var loser = Assert.Single(
                persisted.Exercises,
                x => x.Id == loserId);

            Assert.Equal(
                WorkoutSessionExerciseStatuses.InProgress,
                winner.Status);

            Assert.NotNull(winner.StartedAtUtc);

            Assert.Equal(
                WorkoutSessionExerciseStatuses.Pending,
                loser.Status);

            Assert.Null(loser.StartedAtUtc);

            var retried =
                await WorkoutSessionExecutionTestData
                    .StartExerciseAsync(
                        client,
                        initial.Session.Id,
                        loserId,
                        result.Session.RowVersion);

            Assert.Equal(
                2,
                retried.Session.InProgressExercises);

            Assert.Equal(
                0,
                retried.Session.PendingExercises);

            var final =
                await WorkoutSessionExecutionTestData.LoadAsync(
                    factory,
                    initial.Session.Id);

            Assert.Equal(
                retried.Session.RowVersion,
                Convert.ToBase64String(final.RowVersion));

            Assert.All(final.Exercises, exercise =>
            {
                Assert.Equal(
                    WorkoutSessionExerciseStatuses.InProgress,
                    exercise.Status);

                Assert.NotNull(exercise.StartedAtUtc);
            });
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task ConcurrentDifferentMembers_RemainIndependent()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var firstClient =
            WorkoutSessionTestData.CreateClient(factory);

        using var secondClient =
            WorkoutSessionTestData.CreateClient(factory);

        var firstFixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory,
                firstClient);

        var secondFixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory,
                secondClient);

        var firstSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                firstClient,
                firstFixture);

        var secondSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                secondClient,
                secondFixture);

        var sessions = new[]
        {
            firstSession,
            secondSession
        };

        var clients = new[]
        {
            firstClient,
            secondClient
        };

        var responses = await Task.WhenAll(
            PostStartAsync(
                firstClient,
                firstSession.Session.Id,
                firstSession.Exercises.First().Id,
                firstSession.Session.RowVersion),

            PostStartAsync(
                secondClient,
                secondSession.Session.Id,
                secondSession.Exercises.First().Id,
                secondSession.Session.RowVersion));

        try
        {
            for (var index = 0;
                index < responses.Length;
                index++)
            {
                var response = responses[index];

                var original = sessions[index];

                var target = original.Exercises.First();

                WorkoutSessionDetailResponse result;

                if (response.StatusCode ==
                    HttpStatusCode.Conflict)
                {
                    // SQL Server serializable transactions
                    // may conflict even for independent members.
                    // Retry only recognized concurrency conflicts.

                    await AssertConcurrencyConflictAsync(
                        response);

                    var refreshed =
                        await WorkoutSessionExecutionTestData
                            .GetAsync(
                                clients[index],
                                original.Session.Id);

                    Assert.Equal(
                        original.Session.RowVersion,
                        refreshed.Session.RowVersion);

                    Assert.Equal(
                        0,
                        refreshed.Session.InProgressExercises);

                    result =
                        await WorkoutSessionExecutionTestData
                            .StartExerciseAsync(
                                clients[index],
                                refreshed.Session.Id,
                                target.Id,
                                refreshed.Session.RowVersion);
                }
                else
                {
                    Assert.Equal(
                        HttpStatusCode.OK,
                        response.StatusCode);

                    var body = await response.Content
                        .ReadFromJsonAsync<
                            WorkoutSessionDetailResponse>();

                    Assert.NotNull(body);

                    result = body;
                }

                Assert.Equal(
                    original.Session.Id,
                    result.Session.Id);

                Assert.Equal(
                    original.Session.UserProfileId,
                    result.Session.UserProfileId);

                Assert.NotEqual(
                    original.Session.RowVersion,
                    result.Session.RowVersion);

                Assert.Equal(
                    1,
                    result.Session.InProgressExercises);

                Assert.Equal(
                    1,
                    result.Session.PendingExercises);

                var persisted =
                    await WorkoutSessionExecutionTestData
                        .LoadAsync(
                            factory,
                            original.Session.Id);

                Assert.Equal(
                    original.Session.UserProfileId,
                    persisted.UserProfileId);

                Assert.Equal(
                    result.Session.RowVersion,
                    Convert.ToBase64String(
                        persisted.RowVersion));

                var started = Assert.Single(
                    persisted.Exercises,
                    x => x.Status ==
                        WorkoutSessionExerciseStatuses.InProgress);

                Assert.Equal(target.Id, started.Id);
            }

            Assert.Equal(
                1,
                await WorkoutSessionTestData.CountSessionsAsync(
                    factory,
                    firstFixture.Member.ProfileId));

            Assert.Equal(
                1,
                await WorkoutSessionTestData.CountSessionsAsync(
                    factory,
                    secondFixture.Member.ProfileId));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    private static Task<HttpResponseMessage> PostStartAsync(
        HttpClient client,
        Guid sessionId,
        Guid exerciseId,
        string rowVersion)
    {
        return client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                sessionId,
                exerciseId),

            WorkoutSessionExecutionTestData
                .CreateConcurrencyRequest(rowVersion));
    }

    private static async Task AssertConcurrencyConflictAsync(
        HttpResponseMessage response)
    {
        Assert.Equal(
            HttpStatusCode.Conflict,
            response.StatusCode);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        Assert.Equal(
            "CONCURRENCY_CONFLICT",
            json.RootElement
                .GetProperty("code")
                .GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                json.RootElement
                    .GetProperty("error")
                    .GetString()));
    }
}