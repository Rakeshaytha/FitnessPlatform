using FitnessPlatform.Domain.Constants;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSessionExerciseStartIntegrationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task StartPendingExercise_ReturnsUpdatedSession(
        int exerciseOrder)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = Assert.Single(
            initial.Exercises,
            x => x.ExerciseOrder == exerciseOrder);

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        Assert.Equal(
            initial.Session.Id,
            result.Session.Id);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            result.Session.Status);

        var exercise = Assert.Single(
            result.Exercises,
            x => x.Id == target.Id);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            exercise.Status);

        Assert.Equal(
            WorkoutSessionTestData.DefaultUtcNow.UtcDateTime,
            exercise.StartedAtUtc);

        Assert.Equal(
            WorkoutSessionTestData.DefaultUtcNow.UtcDateTime,
            exercise.UpdatedAtUtc);

        Assert.Null(exercise.CompletedAtUtc);
        Assert.Null(exercise.SkippedAtUtc);
        Assert.Null(exercise.SkipReason);
        Assert.Empty(exercise.Sets);

        Assert.Equal(2, result.Exercises.Count);

        Assert.Equal(
            new[] { 1, 2 },
            result.Exercises.Select(x => x.ExerciseOrder));

        var other = Assert.Single(
            result.Exercises,
            x => x.Id != target.Id);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.Pending,
            other.Status);

        Assert.Null(other.StartedAtUtc);
        Assert.Empty(other.Sets);
    }

    [Fact]
    public async Task StartExercise_UpdatesSessionCounters()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        Assert.Equal(2, initial.Session.PendingExercises);
        Assert.Equal(0, initial.Session.InProgressExercises);

        var target = initial.Exercises
            .OrderBy(x => x.ExerciseOrder)
            .First();

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        Assert.Equal(2, result.Session.TotalExercises);
        Assert.Equal(1, result.Session.PendingExercises);
        Assert.Equal(1, result.Session.InProgressExercises);
        Assert.Equal(0, result.Session.CompletedExercises);
        Assert.Equal(0, result.Session.SkippedExercises);

        Assert.Equal(4, result.Session.TotalPlannedSets);
        Assert.Equal(0, result.Session.TotalRecordedSets);
        Assert.Equal(0, result.Session.CompletedSets);
        Assert.Equal(0, result.Session.SkippedSets);

        Assert.Equal(0m, result.Session.ProgressPercentage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MultipleExercises_CanBeStartedInAnyOrder(
        bool reverseOrder)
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

        if (reverseOrder)
        {
            Array.Reverse(exercises);
        }

        var first = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                exercises[0].Id,
                initial.Session.RowVersion);

        var second = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                exercises[1].Id,
                first.Session.RowVersion);

        Assert.Equal(
            2,
            second.Session.InProgressExercises);

        Assert.Equal(
            0,
            second.Session.PendingExercises);

        Assert.All(second.Exercises, exercise =>
        {
            Assert.Equal(
                WorkoutSessionExerciseStatuses.InProgress,
                exercise.Status);

            Assert.NotNull(exercise.StartedAtUtc);
            Assert.Empty(exercise.Sets);
        });

        Assert.NotEqual(
            initial.Session.RowVersion,
            second.Session.RowVersion);

        Assert.NotEqual(
            first.Session.RowVersion,
            second.Session.RowVersion);
    }

    [Fact]
    public async Task StartExercise_RefreshesActiveSession()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises
            .OrderBy(x => x.ExerciseOrder)
            .First();

        var started = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        var active = await WorkoutSessionExecutionTestData
            .GetActiveAsync(client);

        var details = await WorkoutSessionExecutionTestData
            .GetAsync(client, initial.Session.Id);

        Assert.Equal(
            started.Session.Id,
            active.Session.Id);

        Assert.Equal(
            started.Session.RowVersion,
            active.Session.RowVersion);

        Assert.Equal(
            started.Session.RowVersion,
            details.Session.RowVersion);

        Assert.Equal(
            1,
            active.Session.InProgressExercises);

        Assert.Equal(
            1,
            details.Session.InProgressExercises);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            Assert.Single(
                active.Exercises,
                x => x.Id == target.Id).Status);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            Assert.Single(
                details.Exercises,
                x => x.Id == target.Id).Status);
    }

    [Fact]
    public async Task StartExercise_PreservesExerciseSnapshot()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var before = Assert.Single(
            initial.Exercises,
            x => x.ExerciseId ==
                fixture.Plan.StrengthExerciseId);

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                before.Id,
                initial.Session.RowVersion);

        var after = Assert.Single(
            result.Exercises,
            x => x.Id == before.Id);

        Assert.Equal(before.Id, after.Id);

        Assert.Equal(
            before.WorkoutSessionId,
            after.WorkoutSessionId);

        Assert.Equal(
            before.WorkoutPlanExerciseId,
            after.WorkoutPlanExerciseId);

        Assert.Equal(before.ExerciseId, after.ExerciseId);
        Assert.Equal(before.ExerciseCode, after.ExerciseCode);
        Assert.Equal(before.ExerciseName, after.ExerciseName);
        Assert.Equal(before.ExerciseOrder, after.ExerciseOrder);
        Assert.Equal(before.MuscleGroup, after.MuscleGroup);
        Assert.Equal(before.Equipment, after.Equipment);

        Assert.Equal(
            before.ExerciseInstructions,
            after.ExerciseInstructions);

        Assert.Equal(before.PlannedSets, after.PlannedSets);
        Assert.Equal(before.PlannedReps, after.PlannedReps);

        Assert.Equal(
            before.PlannedRestSeconds,
            after.PlannedRestSeconds);

        Assert.Equal(
            before.PlannedDurationSeconds,
            after.PlannedDurationSeconds);

        Assert.Equal(
            before.PlannedNotes,
            after.PlannedNotes);

        Assert.Equal(before.Notes, after.Notes);

        Assert.Equal(
            initial.Session.WorkoutPlanName,
            result.Session.WorkoutPlanName);

        Assert.Equal(
            initial.Session.WorkoutPlanVersionNumber,
            result.Session.WorkoutPlanVersionNumber);

        Assert.Equal(
            initial.Session.WorkoutDate,
            result.Session.WorkoutDate);

        Assert.Equal(
            initial.Session.StartedAtUtc,
            result.Session.StartedAtUtc);

        Assert.Equal(
            initial.Session.CreatedAtUtc,
            result.Session.CreatedAtUtc);
    }

    [Fact]
    public async Task FixedTimeProvider_StillRegeneratesRowVersion()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises
            .OrderBy(x => x.ExerciseOrder)
            .First();

        var result = await WorkoutSessionExecutionTestData
            .StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        Assert.Equal(
            initial.Session.UpdatedAtUtc,
            result.Session.UpdatedAtUtc);

        Assert.NotEqual(
            initial.Session.RowVersion,
            result.Session.RowVersion);

        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, initial.Session.Id);

        Assert.Equal(
            result.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            result.Session.UpdatedAtUtc,
            persisted.UpdatedAtUtc);

        var exercise = Assert.Single(
            persisted.Exercises,
            x => x.Id == target.Id);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            exercise.Status);

        Assert.Equal(
            WorkoutSessionTestData.DefaultUtcNow.UtcDateTime,
            exercise.StartedAtUtc);
    }
}