namespace FitnessPlatform.Contracts.Nutrition;

public sealed record SafeMealCandidate(
    Guid Id,
    string Name,
    string Cuisine,
    string DietType,
    int? DailyCalories,
    string Schedule,
    IReadOnlyList<string> DeclaredAllergens);

public sealed record SafeMealSearchResponse(
    IReadOnlyList<SafeMealCandidate> EligibleMeals,
    IReadOnlyList<string> AppliedExclusions,
    int ExcludedByAllergenCount,
    int ExcludedByUnknownAllergenCount,
    string? FallbackGuidance,
    string? EditPreferencesRoute);
