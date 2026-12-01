namespace FitnessPlatform.Contracts.Nutrition;

public sealed record NutritionIntake(decimal? HeightCm, decimal? WeightKg, decimal? Bmi, string? Allergies,
    string? Cuisine, string? DietType, bool AdultEligible);
public sealed record NutritionSample(Guid Id, string Name, string Cuisine, string DietType, int? DailyCalories, string Schedule);
public sealed record NutritionSampleSearch(IReadOnlyList<NutritionSample> Items, bool AllergyReviewNeeded);
public sealed record NutritionProfessionalOption(Guid Id, string Name, string Specialty, string Language, string Location,
    string Credential, bool Verified, bool Available);
public sealed record NutritionDraftOption(Guid Id, NutritionSample Plan, Guid? ProfessionalId, string? ProfessionalName,
    string Status, bool ShareProfile, string? Feedback);
public sealed record SaveNutritionDraft(Guid SampleId);
public sealed record RequestNutritionReview(Guid ProfessionalId, bool ShareProfile);
public sealed record CompleteNutritionReview(string Feedback);
public sealed record NutritionReviewOption(Guid DraftId, string ProfessionalName, NutritionSample Plan,
    NutritionIntake? SharedProfile, string Status, string? Feedback);
