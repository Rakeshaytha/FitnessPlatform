using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class
    WorkoutSessionExerciseStartPersistenceIntegrationTests
{
    [Fact]
    public async Task StartExercise_PersistsParentAndChildChanges()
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

        var before = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, initial.Session.Id);

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        var after = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, initial.Session.Id);

        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.UserProfileId, after.UserProfileId);
        Assert.Equal(before.WorkoutPlanId, after.WorkoutPlanId);
        Assert.Equal(before.WorkoutPlanDayId, after.WorkoutPlanDayId);
        Assert.Equal(before.WorkoutDate, after.WorkoutDate);
        Assert.Equal(before.StartedAtUtc, after.StartedAtUtc);
        Assert.Equal(before.CreatedAtUtc, after.CreatedAtUtc);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            after.Status);

        Assert.NotEqual(
            Convert.ToBase64String(before.RowVersion),
            Convert.ToBase64String(after.RowVersion));

        Assert.Equal(
            result.Session.RowVersion,
            Convert.ToBase64String(after.RowVersion));

        var exercise = Assert.Single(
            after.Exercises,
            x => x.Id == target.Id);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            exercise.Status);

        Assert.Equal(
            WorkoutSessionTestData.DefaultUtcNow.UtcDateTime,
            exercise.StartedAtUtc);

        Assert.Equal(
            result.Session.UpdatedAtUtc,
            after.UpdatedAtUtc);

        Assert.Equal(
            exercise.StartedAtUtc,
            exercise.UpdatedAtUtc);

        Assert.Null(exercise.CompletedAtUtc);
        Assert.Null(exercise.SkippedAtUtc);
        Assert.Empty(exercise.Sets);

        Assert.Equal(
            before.Exercises.Count,
            after.Exercises.Count);
    }

    [Fact]
    public async Task StartExercise_PreservesOtherExerciseData()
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
            .AddPerformanceAsync(
                factory,
                initial.Session.Id);

        var before = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        var completed = Assert.Single(
            before.Exercises,
            x => x.Status ==
                WorkoutSessionExerciseStatuses.Completed);

        var pending = Assert.Single(
            before.Exercises,
            x => x.Status ==
                WorkoutSessionExerciseStatuses.Pending);

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                before.Session.Id,
                pending.Id,
                before.Session.RowVersion);

        var after = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, before.Session.Id);

        var preserved = Assert.Single(
            after.Exercises,
            x => x.Id == completed.Id);

        Assert.Equal(completed.Status, preserved.Status);
        Assert.Equal(completed.StartedAtUtc, preserved.StartedAtUtc);
        Assert.Equal(completed.CompletedAtUtc, preserved.CompletedAtUtc);
        Assert.Equal(completed.UpdatedAtUtc, preserved.UpdatedAtUtc);
        Assert.Equal(completed.Notes, preserved.Notes);

        Assert.Equal(
            completed.Sets.Count,
            preserved.Sets.Count);

        foreach (var expected in completed.Sets)
        {
            var actual = Assert.Single(
                preserved.Sets,
                x => x.Id == expected.Id);

            Assert.Equal(expected.SetNumber, actual.SetNumber);
            Assert.Equal(expected.SetType, actual.SetType);
            Assert.Equal(expected.Status, actual.Status);
            Assert.Equal(expected.ActualReps, actual.ActualReps);
            Assert.Equal(expected.ActualWeightKg, actual.ActualWeightKg);
            Assert.Equal(expected.ActualDurationSeconds, actual.ActualDurationSeconds);
            Assert.Equal(expected.ActualDistanceMeters, actual.ActualDistanceMeters);
            Assert.Equal(expected.ActualRestSeconds, actual.ActualRestSeconds);
            Assert.Equal(expected.Rpe, actual.Rpe);
            Assert.Equal(expected.Notes, actual.Notes);
            Assert.Equal(expected.CompletedAtUtc, actual.CompletedAtUtc);
            Assert.Equal(expected.UpdatedAtUtc, actual.UpdatedAtUtc);
        }

        Assert.Equal(1, result.Session.CompletedExercises);
        Assert.Equal(1, result.Session.InProgressExercises);
        Assert.Equal(2, result.Session.CompletedSets);
        Assert.Equal(2, result.Session.TotalRecordedSets);

        Assert.Equal(
            result.Session.RowVersion,
            Convert.ToBase64String(after.RowVersion));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAfterSave_RollsBackExerciseAndSession(
        bool retry)
    {
        var interceptor =
            new ExerciseStartFailureInterceptor();

        using var factory =
            new FitnessPlatformWebApplicationFactory(
                interceptor,
                new WorkoutSessionTestTimeProvider(
                    WorkoutSessionTestData.DefaultUtcNow));

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises.First();

        interceptor.Arm(
            initial.Session.Id,
            target.Id);

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                initial.Session.Id,
                target.Id),

            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                initial.Session.RowVersion));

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

        Assert.Equal(1, interceptor.TriggerCount);

        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, initial.Session.Id);

        Assert.Equal(
            initial.Session.RowVersion,
            Convert.ToBase64String(
                persisted.RowVersion));

        Assert.Equal(
            initial.Session.UpdatedAtUtc,
            persisted.UpdatedAtUtc);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            persisted.Status);

        Assert.Equal(
            initial.Exercises.Count,
            persisted.Exercises.Count);

        Assert.All(persisted.Exercises, exercise =>
        {
            Assert.Equal(
                WorkoutSessionExerciseStatuses.Pending,
                exercise.Status);

            Assert.Null(exercise.StartedAtUtc);
            Assert.Null(exercise.CompletedAtUtc);
            Assert.Null(exercise.SkippedAtUtc);
            Assert.Empty(exercise.Sets);
        });

        if (retry)
        {
            var result =
                await WorkoutSessionExecutionTestData
                    .StartExerciseAsync(
                        client,
                        initial.Session.Id,
                        target.Id,
                        initial.Session.RowVersion);

            Assert.Equal(
                1,
                result.Session.InProgressExercises);

            Assert.Equal(
                1,
                result.Session.PendingExercises);

            Assert.NotEqual(
                initial.Session.RowVersion,
                result.Session.RowVersion);

            var final =
                await WorkoutSessionExecutionTestData
                    .LoadAsync(
                        factory,
                        initial.Session.Id);

            Assert.Equal(
                result.Session.RowVersion,
                Convert.ToBase64String(
                    final.RowVersion));

            var exercise = Assert.Single(
                final.Exercises,
                x => x.Id == target.Id);

            Assert.Equal(
                WorkoutSessionExerciseStatuses.InProgress,
                exercise.Status);

            Assert.NotNull(exercise.StartedAtUtc);

            Assert.Equal(1, interceptor.TriggerCount);
        }
    }

    private sealed class ExerciseStartFailureInterceptor
        : SaveChangesInterceptor
    {
        private Guid _sessionId;
        private Guid _exerciseId;
        private int _triggerCount;

        public int TriggerCount =>
            Volatile.Read(ref _triggerCount);

        public void Arm(
            Guid sessionId,
            Guid exerciseId)
        {
            _sessionId = sessionId;
            _exerciseId = exerciseId;
        }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is FitnessPlatformDbContext db
                && db.Database.CurrentTransaction is not null
                && result > 0
                && _sessionId != Guid.Empty
                && _exerciseId != Guid.Empty)
            {
                var session = db.ChangeTracker
                    .Entries<WorkoutSession>()
                    .Select(x => x.Entity)
                    .FirstOrDefault(
                        x => x.Id == _sessionId);

                var exercise = db.ChangeTracker
                    .Entries<WorkoutSessionExercise>()
                    .Select(x => x.Entity)
                    .FirstOrDefault(
                        x => x.Id == _exerciseId
                            && x.WorkoutSessionId == _sessionId
                            && x.Status ==
                                WorkoutSessionExerciseStatuses.InProgress);

                if (session is not null
                    && exercise is not null
                    && Interlocked.CompareExchange(
                        ref _triggerCount,
                        1,
                        0) == 0)
                {
                    throw new DbUpdateConcurrencyException(
                        "Simulated exercise persistence failure.");
                }
            }

            return base.SavedChangesAsync(
                eventData,
                result,
                cancellationToken);
        }
    }
}