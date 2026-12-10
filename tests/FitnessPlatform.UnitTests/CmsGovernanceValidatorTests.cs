using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Application.WorkoutPlans;

namespace FitnessPlatform.UnitTests;

public sealed class CmsGovernanceValidatorTests
{
    [Theory]
    [InlineData("user-a", "user-b", true)]
    [InlineData("user-a", "user-a", false)]
    [InlineData("USER-A", "user-a", false)]
    [InlineData("user-a", null, false)]
    [InlineData("user-a", "  ", false)]
    [InlineData(null, "user-b", true)]
    public void EnforcesIndependentReviewerSeparation(string? submitter, string? reviewer, bool expected)
    {
        Assert.Equal(expected, ExerciseReviewWorkflowValidator.IsIndependentReviewer(submitter, reviewer));
        Assert.Equal(expected, WorkoutPlanReviewWorkflowValidator.IsIndependentReviewer(submitter, reviewer));
    }

    [Theory]
    [InlineData("INC-2026-001", "Safety review flagged unsafe movement cue.", true)]
    [InlineData("AB", "Safety review flagged unsafe movement cue.", false)]
    [InlineData("", "Safety review flagged unsafe movement cue.", false)]
    [InlineData("INC-2026-001", "Bad", false)]
    [InlineData("INC-2026-001", "   ", false)]
    public void ValidatesEmergencyDisableInputs(string incidentRef, string reason, bool valid)
    {
        var exerciseError = ExerciseReviewWorkflowValidator.ValidateEmergencyDisable(incidentRef, reason);
        var planError = WorkoutPlanReviewWorkflowValidator.ValidateEmergencyDisable(incidentRef, reason);
        Assert.Equal(valid, exerciseError is null);
        Assert.Equal(valid, planError is null);
    }
}
