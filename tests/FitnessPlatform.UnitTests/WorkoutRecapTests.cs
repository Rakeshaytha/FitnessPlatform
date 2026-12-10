using FitnessPlatform.Contracts.WorkoutSessions;
using Xunit;

namespace FitnessPlatform.UnitTests;

public sealed class WorkoutRecapTests
{
    [Fact]
    public void SuggestsOneExtraRepOnlyWhenAlreadyLoggedAtSameWeight()
    {
        var recap = WorkoutRecap.From(Workout("Completed", Set(1, 10, 17.5m),
            Set(2, 15, 15m), Set(3, 12, 17.5m)));

        Assert.NotNull(recap);
        Assert.Equal(new[] { 10, 12 }, recap.Reps);
        Assert.Equal(11, recap.NextReps);
    }

    [Fact]
    public void ExcludesWarmupsAndWithholdsAnIncreaseAfterAHighEffortFirstSet()
    {
        var first = Set(2, 10, 17.5m);
        first.Rpe = 9;
        var warmup = Set(1, 20, 17.5m);
        warmup.SetType = "Warmup";
        var recap = WorkoutRecap.From(Workout("Completed", warmup, first, Set(3, 12, 17.5m)));

        Assert.NotNull(recap);
        Assert.Equal(new[] { 10, 12 }, recap.Reps);
        Assert.Null(recap.NextReps);
    }

    [Theory]
    [InlineData("InProgress")]
    [InlineData("Cancelled")]
    public void DoesNotRecapUnfinishedOrDiscardedSessions(string status) =>
        Assert.Null(WorkoutRecap.From(Workout(status, Set(1, 10, 17.5m))));

    private static WorkoutSessionDetailResponse Workout(string status, params WorkoutSessionSetResponse[] sets) =>
        new()
        {
            Session = new WorkoutSessionResponse { Status = status },
            Exercises = [new WorkoutSessionExerciseResponse { Status = "Completed", Sets = [.. sets] }]
        };

    private static WorkoutSessionSetResponse Set(int number, int reps, decimal weight) =>
        new()
        {
            SetNumber = number, Status = "Completed", SetType = "Working",
            ActualReps = reps, ActualWeightKg = weight
        };
}
