using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class
    WorkoutSessionExerciseStartLifecycleIntegrationTests
{
    [Theory]
    [InlineData(WorkoutSessionStatuses.Paused)]
    [InlineData(WorkoutSessionStatuses.Completed)]
    [InlineData(WorkoutSessionStatuses.Cancelled)]
    public async Task SessionNotInProgress_RejectsExerciseStart(
        string sessionStatus)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        await WorkoutSessionExecutionTestData.SetStatusAsync(
            factory,
            initial.Session.Id,
            sessionStatus);

        var before = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        Assert.Equal(
            sessionStatus,
            before.Session.Status);

        var target = before.Exercises.First();

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                before.Session.Id,
                target.Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                before.Session.RowVersion));

        await AssertConflictAsync(
            response,
            "WORKOUT_SESSION_NOT_IN_PROGRESS");

        await AssertSessionUnchangedAsync(
            factory,
            before);
    }

    [Theory]
    [InlineData(WorkoutSessionExerciseStatuses.InProgress)]
    [InlineData(WorkoutSessionExerciseStatuses.Completed)]
    [InlineData(WorkoutSessionExerciseStatuses.Skipped)]
    public async Task ExerciseNotPending_RejectsExerciseStart(
        string exerciseStatus)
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

        await SetExerciseStatusAsync(
            factory,
            initial.Session.Id,
            target.Id,
            exerciseStatus);

        var before = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            before.Session.Status);

        Assert.Equal(
            exerciseStatus,
            Assert.Single(
                before.Exercises,
                x => x.Id == target.Id).Status);

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                before.Session.Id,
                target.Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                before.Session.RowVersion));

        await AssertConflictAsync(
            response,
            "WORKOUT_SESSION_EXERCISE_NOT_PENDING");

        await AssertSessionUnchangedAsync(
            factory,
            before);
    }

    [Fact]
    public async Task RepeatedStartWithLatestRowVersion_ReturnsConflict()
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

        var started = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                started.Session.Id,
                target.Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                started.Session.RowVersion));

        await AssertConflictAsync(
            response,
            "WORKOUT_SESSION_EXERCISE_NOT_PENDING");

        await AssertSessionUnchangedAsync(
            factory,
            started);
    }

    [Theory]
    [InlineData(WorkoutSessionExerciseStatuses.Completed)]
    [InlineData(WorkoutSessionExerciseStatuses.Skipped)]
    public async Task PendingExercise_CanStartAfterOtherExerciseIsTerminal(
        string previousExerciseStatus)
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

        var previous = exercises[0];
        var target = exercises[1];

        await SetExerciseStatusAsync(
            factory,
            initial.Session.Id,
            previous.Id,
            previousExerciseStatus);

        var before = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                before.Session.Id,
                target.Id,
                before.Session.RowVersion);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            result.Session.Status);

        var previousExercise = Assert.Single(
            result.Exercises,
            x => x.Id == previous.Id);

        var startedExercise = Assert.Single(
            result.Exercises,
            x => x.Id == target.Id);

        Assert.Equal(
            previousExerciseStatus,
            previousExercise.Status);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            startedExercise.Status);

        Assert.NotNull(startedExercise.StartedAtUtc);

        Assert.Equal(0, result.Session.PendingExercises);
        Assert.Equal(1, result.Session.InProgressExercises);

        Assert.Equal(
            previousExerciseStatus ==
                WorkoutSessionExerciseStatuses.Completed
                    ? 1 : 0,
            result.Session.CompletedExercises);

        Assert.Equal(
            previousExerciseStatus ==
                WorkoutSessionExerciseStatuses.Skipped
                    ? 1 : 0,
            result.Session.SkippedExercises);

        Assert.Equal(
            50m,
            result.Session.ProgressPercentage);

        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, result.Session.Id);

        Assert.Equal(
            result.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            previousExerciseStatus,
            Assert.Single(
                persisted.Exercises,
                x => x.Id == previous.Id).Status);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            Assert.Single(
                persisted.Exercises,
                x => x.Id == target.Id).Status);
    }

    [Fact]
    public async Task ExistingSession_CanStartExerciseAfterAssignmentDeactivation()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        await WorkoutSessionExecutionTestData
            .DeactivateAssignmentAsync(
                factory,
                fixture.AssignmentId);

        var before = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        var target = before.Exercises.First();

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                before.Session.Id,
                target.Id,
                before.Session.RowVersion);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            result.Session.Status);

        Assert.Equal(
            fixture.AssignmentId,
            result.Session.MemberWorkoutPlanAssignmentId);

        Assert.Equal(
            initial.Session.WorkoutPlanId,
            result.Session.WorkoutPlanId);

        Assert.Equal(
            initial.Session.WorkoutPlanName,
            result.Session.WorkoutPlanName);

        Assert.Equal(
            initial.Session.WorkoutPlanVersionNumber,
            result.Session.WorkoutPlanVersionNumber);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            Assert.Single(
                result.Exercises,
                x => x.Id == target.Id).Status);

        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, result.Session.Id);

        Assert.Equal(
            result.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            Assert.Single(
                persisted.Exercises,
                x => x.Id == target.Id).Status);
    }

    private static async Task SetExerciseStatusAsync(
        FitnessPlatformWebApplicationFactory factory,
        Guid sessionId,
        Guid exerciseId,
        string status)
    {
        await WorkoutSessionExecutionTestData.UpdateAsync(
            factory,
            sessionId,
            session =>
            {
                var exercise = session.Exercises
                    .Single(x => x.Id == exerciseId);

                var timestamp = session.StartedAtUtc;

                exercise.Status = status;
                exercise.StartedAtUtc = null;
                exercise.CompletedAtUtc = null;
                exercise.SkippedAtUtc = null;
                exercise.SkipReason = null;

                switch (status)
                {
                    case WorkoutSessionExerciseStatuses.InProgress:

                        exercise.StartedAtUtc = timestamp;
                        break;

                    case WorkoutSessionExerciseStatuses.Completed:

                        exercise.StartedAtUtc = timestamp;
                        exercise.CompletedAtUtc = timestamp;
                        break;

                    case WorkoutSessionExerciseStatuses.Skipped:

                        exercise.SkippedAtUtc = timestamp;
                        exercise.SkipReason = "Lifecycle test fixture";
                        break;

                    default:

                        throw new ArgumentOutOfRangeException(
                            nameof(status));
                }

                exercise.UpdatedAtUtc = timestamp;
            });
    }

    private static async Task AssertConflictAsync(
        HttpResponseMessage response,
        string expectedCode)
    {
        Assert.Equal(
            HttpStatusCode.Conflict,
            response.StatusCode);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        Assert.Equal(
            expectedCode,
            json.RootElement
                .GetProperty("code")
                .GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                json.RootElement
                    .GetProperty("error")
                    .GetString()));
    }

    private static async Task AssertSessionUnchangedAsync(
        FitnessPlatformWebApplicationFactory factory,
        WorkoutSessionDetailResponse expected)
    {
        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, expected.Session.Id);

        Assert.Equal(
            expected.Session.Status,
            persisted.Status);

        Assert.Equal(
            expected.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            expected.Session.UpdatedAtUtc,
            persisted.UpdatedAtUtc);

        Assert.Equal(
            expected.Session.StartedAtUtc,
            persisted.StartedAtUtc);

        Assert.Equal(
            expected.Session.PausedAtUtc,
            persisted.PausedAtUtc);

        Assert.Equal(
            expected.Session.CompletedAtUtc,
            persisted.CompletedAtUtc);

        Assert.Equal(
            expected.Session.CancelledAtUtc,
            persisted.CancelledAtUtc);

        Assert.Equal(
            expected.Session.TotalPausedSeconds,
            persisted.TotalPausedSeconds);

        Assert.Equal(
            expected.Session.TotalDurationSeconds,
            persisted.TotalDurationSeconds);

        Assert.Equal(
            expected.Session.Notes,
            persisted.Notes);

        Assert.Equal(
            expected.Exercises.Count,
            persisted.Exercises.Count);

        foreach (var expectedExercise in expected.Exercises)
        {
            var actual = Assert.Single(
                persisted.Exercises,
                x => x.Id == expectedExercise.Id);

            Assert.Equal(
                expectedExercise.Status,
                actual.Status);

            Assert.Equal(
                expectedExercise.StartedAtUtc,
                actual.StartedAtUtc);

            Assert.Equal(
                expectedExercise.CompletedAtUtc,
                actual.CompletedAtUtc);

            Assert.Equal(
                expectedExercise.SkippedAtUtc,
                actual.SkippedAtUtc);

            Assert.Equal(
                expectedExercise.UpdatedAtUtc,
                actual.UpdatedAtUtc);

            Assert.Equal(
                expectedExercise.Notes,
                actual.Notes);

            Assert.Equal(
                expectedExercise.SkipReason,
                actual.SkipReason);

            Assert.Equal(
                expectedExercise.Sets.Count,
                actual.Sets.Count);

            foreach (var expectedSet in expectedExercise.Sets)
            {
                var actualSet = Assert.Single(
                    actual.Sets,
                    x => x.Id == expectedSet.Id);

                Assert.Equal(
                    expectedSet.Status,
                    actualSet.Status);

                Assert.Equal(
                    expectedSet.SetNumber,
                    actualSet.SetNumber);

                Assert.Equal(
                    expectedSet.SetType,
                    actualSet.SetType);

                Assert.Equal(
                    expectedSet.ActualReps,
                    actualSet.ActualReps);

                Assert.Equal(
                    expectedSet.ActualWeightKg,
                    actualSet.ActualWeightKg);

                Assert.Equal(
                    expectedSet.CompletedAtUtc,
                    actualSet.CompletedAtUtc);

                Assert.Equal(
                    expectedSet.UpdatedAtUtc,
                    actualSet.UpdatedAtUtc);
            }
        }
    }
}