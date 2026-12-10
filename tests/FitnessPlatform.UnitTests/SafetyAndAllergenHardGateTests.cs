using FitnessPlatform.Application.Nutrition;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.UnitTests;

public sealed class SafetyAndAllergenHardGateTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AllNoAnswersYieldEligiblePathwaysAndClearPlanningCode()
    {
        var request = new SubmitSafetyScreeningRequest(
            SafetyScreeningAnswers.CurrentQuestionnaireVersion,
            "No", "No", "No", "No", "No");

        Assert.Null(SafetyScreeningEvaluator.Validate(request));
        var result = SafetyScreeningEvaluator.Evaluate(request, FixedNow);

        Assert.Equal(SafetyPathwayStatuses.Eligible, result.TrainingPathwayStatus);
        Assert.Equal(SafetyPathwayStatuses.Eligible, result.NutritionPathwayStatus);
        Assert.Empty(result.ActiveHoldCodes);
        Assert.Empty(result.ReviewedGuidance);
        Assert.Equal("None", SafetyScreeningEvaluator.ToPlanningInjuriesCode(result));
    }

    [Fact]
    public void UnsureOnAcuteSymptomsHoldsTrainingWithoutHoldingNutrition()
    {
        var request = new SubmitSafetyScreeningRequest(
            SafetyScreeningAnswers.CurrentQuestionnaireVersion,
            "Unsure", "No", "No", "No", "No");

        Assert.Null(SafetyScreeningEvaluator.Validate(request));
        var result = SafetyScreeningEvaluator.Evaluate(request, FixedNow);

        Assert.Equal(SafetyPathwayStatuses.Hold, result.TrainingPathwayStatus);
        Assert.Equal(SafetyPathwayStatuses.Eligible, result.NutritionPathwayStatus);
        Assert.Contains("ACUTE_SYMPTOMS_OR_INJURY", result.ActiveHoldCodes);
        Assert.True(MemberPlanningEligibility.RequiresSafetyReview(SafetyScreeningEvaluator.ToPlanningInjuriesCode(result)));
    }

    [Fact]
    public void YesOnEatingDisorderHoldsNutritionWithoutHoldingTraining()
    {
        var request = new SubmitSafetyScreeningRequest(
            SafetyScreeningAnswers.CurrentQuestionnaireVersion,
            "No", "No", "No", "Yes", "No");

        var result = SafetyScreeningEvaluator.Evaluate(request, FixedNow);

        Assert.Equal(SafetyPathwayStatuses.Eligible, result.TrainingPathwayStatus);
        Assert.Equal(SafetyPathwayStatuses.Hold, result.NutritionPathwayStatus);
        Assert.Contains("EATING_DISORDER_CONCERN", result.ActiveHoldCodes);
    }

    [Theory]
    [InlineData("2025-01-v1", "No")]
    [InlineData(SafetyScreeningAnswers.CurrentQuestionnaireVersion, "Maybe")]
    [InlineData(SafetyScreeningAnswers.CurrentQuestionnaireVersion, "")]
    public void RejectsInvalidQuestionnaireVersionOrAnswer(string version, string answer)
    {
        var request = new SubmitSafetyScreeningRequest(version, answer, "No", "No", "No", "No");
        Assert.NotNull(SafetyScreeningEvaluator.Validate(request));
    }

    [Fact]
    public void DisqualifiesMealsWithExcludedAllergensOrUnknownProvenance()
    {
        var exclusions = AllergenSafetyEvaluator.ParseExclusions("Peanuts, Dairy");

        var safeEval = AllergenSafetyEvaluator.EvaluateMeal(
            [new("Dal", "None"), new("Steamed Rice", "Allergen-free")], exclusions);
        Assert.Equal(MealAllergenOutcome.Eligible, safeEval.Outcome);

        var peanutEval = AllergenSafetyEvaluator.EvaluateMeal(
            [new("Chana Bowl", "Contains peanuts")], exclusions);
        Assert.Equal(MealAllergenOutcome.ContainsExcludedAllergen, peanutEval.Outcome);
        Assert.Contains("peanuts", peanutEval.MatchedExclusions);

        var paneerEval = AllergenSafetyEvaluator.EvaluateMeal(
            [new("Paneer Tikka", "paneer")], exclusions);
        Assert.Equal(MealAllergenOutcome.ContainsExcludedAllergen, paneerEval.Outcome);
        Assert.Contains("dairy", paneerEval.MatchedExclusions);

        var unknownEval = AllergenSafetyEvaluator.EvaluateMeal(
            [new("House Curry", "Unknown")], exclusions);
        Assert.Equal(MealAllergenOutcome.UnknownAllergenStatus, unknownEval.Outcome);

        var missingMetaEval = AllergenSafetyEvaluator.EvaluateMeal(
            [new("Unverified Sauce", null)], exclusions);
        Assert.Equal(MealAllergenOutcome.UnknownAllergenStatus, missingMetaEval.Outcome);

        var emptyIngredientsEval = AllergenSafetyEvaluator.EvaluateMeal([], exclusions);
        Assert.Equal(MealAllergenOutcome.UnknownAllergenStatus, emptyIngredientsEval.Outcome);
    }

    [Fact]
    public void BroadNutsExclusionCoversPeanutsAndTreeNuts()
    {
        var exclusions = AllergenSafetyEvaluator.ParseExclusions("nuts");
        var almondEval = AllergenSafetyEvaluator.EvaluateMeal([new("Almond Milk", "Almonds")], exclusions);
        Assert.Equal(MealAllergenOutcome.ContainsExcludedAllergen, almondEval.Outcome);
    }
}
