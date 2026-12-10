namespace FitnessPlatform.Contracts.Profiles;

public static class SafetyScreeningAnswers
{
    public const string No = "No";
    public const string Yes = "Yes";
    public const string Unsure = "Unsure";
    public const string CurrentQuestionnaireVersion = "2026-12-v1";

    public static readonly IReadOnlySet<string> Valid = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        No, Yes, Unsure
    };
}

public static class SafetyPathwayStatuses
{
    public const string Eligible = "Eligible";
    public const string Hold = "Hold";
    public const string Unscreened = "Unscreened";
}

public sealed record SubmitSafetyScreeningRequest(
    string QuestionnaireVersion,
    string AcuteSymptomsOrInjury,
    string ClinicianRestriction,
    string PregnancyOrPostpartum,
    string EatingDisorderConcern,
    string SevereAllergyOrMedicalDiet);

public sealed record SafetyScreeningStatusResponse(
    string QuestionnaireVersion,
    string TrainingPathwayStatus,
    string NutritionPathwayStatus,
    IReadOnlyList<string> ActiveHoldCodes,
    IReadOnlyList<string> ReviewedGuidance,
    DateTimeOffset? EvaluatedAtUtc);
