using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Application.WorkoutPlans;

public static class SafetyScreeningEvaluator
{
    public static string? Validate(SubmitSafetyScreeningRequest? request)
    {
        if (request is null)
            return "Safety screening answers are required.";

        if (!string.Equals(request.QuestionnaireVersion?.Trim(), SafetyScreeningAnswers.CurrentQuestionnaireVersion, StringComparison.Ordinal))
            return $"Use the current safety questionnaire version ({SafetyScreeningAnswers.CurrentQuestionnaireVersion}).";

        var answers = new[]
        {
            request.AcuteSymptomsOrInjury,
            request.ClinicianRestriction,
            request.PregnancyOrPostpartum,
            request.EatingDisorderConcern,
            request.SevereAllergyOrMedicalDiet
        };

        if (answers.Any(a => string.IsNullOrWhiteSpace(a) || !SafetyScreeningAnswers.Valid.Contains(a.Trim())))
            return "Answer each safety question with No, Yes, or Unsure.";

        return null;
    }

    public static SafetyScreeningStatusResponse Evaluate(
        SubmitSafetyScreeningRequest request,
        DateTimeOffset evaluatedAtUtc)
    {
        var holdCodes = new List<string>();
        var guidance = new List<string>();

        var acute = Flagged(request.AcuteSymptomsOrInjury);
        var clinician = Flagged(request.ClinicianRestriction);
        var pregnancy = Flagged(request.PregnancyOrPostpartum);
        var eatingDisorder = Flagged(request.EatingDisorderConcern);
        var medicalDiet = Flagged(request.SevereAllergyOrMedicalDiet);

        if (acute)
        {
            holdCodes.Add("ACUTE_SYMPTOMS_OR_INJURY");
            guidance.Add("Personalized training is paused while acute symptoms or injuries are unresolved. Seek qualified medical advice before resuming structured workouts.");
        }

        if (clinician)
        {
            holdCodes.Add("CLINICIAN_RESTRICTION");
            guidance.Add("Personalized training is paused due to a clinician-imposed restriction. Confirm clearance with your clinician before activating a plan.");
        }

        if (pregnancy)
        {
            holdCodes.Add("PREGNANCY_OR_POSTPARTUM");
            guidance.Add("Standard automated training plans are held during pregnancy or postpartum recovery. Consult a qualified perinatal clinician or specialist.");
        }

        if (eatingDisorder)
        {
            holdCodes.Add("EATING_DISORDER_CONCERN");
            guidance.Add("Personalized nutrition targets are paused. Please connect with a qualified healthcare professional or registered dietitian for tailored support.");
        }

        if (medicalDiet)
        {
            holdCodes.Add("SEVERE_ALLERGY_OR_MEDICAL_DIET");
            guidance.Add("Automated meal suggestions are paused for severe allergies or medical diets. Review options with a registered dietitian and keep allergen exclusions up to date.");
        }

        var trainingHold = acute || clinician || pregnancy;
        var nutritionHold = eatingDisorder || medicalDiet;

        return new SafetyScreeningStatusResponse(
            SafetyScreeningAnswers.CurrentQuestionnaireVersion,
            trainingHold ? SafetyPathwayStatuses.Hold : SafetyPathwayStatuses.Eligible,
            nutritionHold ? SafetyPathwayStatuses.Hold : SafetyPathwayStatuses.Eligible,
            holdCodes,
            guidance,
            evaluatedAtUtc);
    }

    public static string ToPlanningInjuriesCode(SafetyScreeningStatusResponse evaluation) =>
        evaluation.TrainingPathwayStatus == SafetyPathwayStatuses.Eligible
            ? "None"
            : $"SAFETY_HOLD:{string.Join(',', evaluation.ActiveHoldCodes.Where(c => c is "ACUTE_SYMPTOMS_OR_INJURY" or "CLINICIAN_RESTRICTION" or "PREGNANCY_OR_POSTPARTUM"))}";

    private static bool Flagged(string answer) =>
        !string.Equals(answer.Trim(), SafetyScreeningAnswers.No, StringComparison.OrdinalIgnoreCase);
}
