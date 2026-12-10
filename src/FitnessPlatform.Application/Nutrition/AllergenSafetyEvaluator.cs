namespace FitnessPlatform.Application.Nutrition;

public enum MealAllergenOutcome
{
    Eligible,
    ContainsExcludedAllergen,
    UnknownAllergenStatus
}

public sealed record IngredientAllergenInfo(string Name, string? AllergenInformation);

public sealed record MealAllergenEvaluation(
    MealAllergenOutcome Outcome,
    IReadOnlyList<string> DeclaredAllergens,
    IReadOnlyList<string> MatchedExclusions);

public static class AllergenSafetyEvaluator
{
    public const string ReviewedFallbackGuidance =
        "No reviewed meals currently match all of your allergen exclusions with verified ingredient provenance. " +
        "Review your food preferences or consult a registered dietitian before selecting unverified dishes.";

    private static readonly Dictionary<string, string> CanonicalAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["peanut"] = "peanuts",
        ["peanuts"] = "peanuts",
        ["groundnut"] = "peanuts",
        ["groundnuts"] = "peanuts",
        ["tree nut"] = "tree nuts",
        ["tree nuts"] = "tree nuts",
        ["nut"] = "nuts",
        ["nuts"] = "nuts",
        ["almond"] = "tree nuts",
        ["almonds"] = "tree nuts",
        ["cashew"] = "tree nuts",
        ["cashews"] = "tree nuts",
        ["walnut"] = "tree nuts",
        ["walnuts"] = "tree nuts",
        ["milk"] = "dairy",
        ["dairy"] = "dairy",
        ["lactose"] = "dairy",
        ["cheese"] = "dairy",
        ["paneer"] = "dairy",
        ["ghee"] = "dairy",
        ["egg"] = "eggs",
        ["eggs"] = "eggs",
        ["wheat"] = "gluten",
        ["gluten"] = "gluten",
        ["soy"] = "soy",
        ["soya"] = "soy",
        ["soybean"] = "soy",
        ["soybeans"] = "soy",
        ["sesame"] = "sesame",
        ["fish"] = "fish",
        ["shellfish"] = "shellfish",
        ["crustacean"] = "shellfish",
        ["crustaceans"] = "shellfish",
        ["shrimp"] = "shellfish",
        ["prawns"] = "shellfish"
    };

    private static readonly HashSet<string> ExplicitNoneTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "none", "no", "no allergens", "allergen-free", "allergen free", "free", "nil", "n/a"
    };

    private static readonly HashSet<string> UnknownTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "unknown", "unverified", "unspecified", "unsure", "tbd", "pending"
    };

    public static IReadOnlyList<string> ParseExclusions(string? planningAllergies)
    {
        if (string.IsNullOrWhiteSpace(planningAllergies))
            return [];

        var trimmed = planningAllergies.Trim();
        if (ExplicitNoneTokens.Contains(trimmed))
            return [];

        return SplitTokens(trimmed)
            .Where(t => !ExplicitNoneTokens.Contains(t))
            .Select(NormalizeToken)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static MealAllergenEvaluation EvaluateMeal(
        IReadOnlyList<IngredientAllergenInfo> ingredients,
        IReadOnlyList<string> memberExclusions)
    {
        var hasExclusions = memberExclusions.Count > 0;
        if (ingredients.Count == 0)
        {
            return hasExclusions
                ? new MealAllergenEvaluation(MealAllergenOutcome.UnknownAllergenStatus, [], [])
                : new MealAllergenEvaluation(MealAllergenOutcome.Eligible, [], []);
        }

        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasUnknown = false;

        foreach (var ingredient in ingredients)
        {
            if (string.IsNullOrWhiteSpace(ingredient.AllergenInformation))
            {
                hasUnknown = true;
                continue;
            }

            var raw = ingredient.AllergenInformation.Trim();
            if (ExplicitNoneTokens.Contains(raw))
                continue;

            var tokens = SplitTokens(raw);
            if (tokens.Count == 0 || tokens.Any(t => UnknownTokens.Contains(t)))
            {
                hasUnknown = true;
                continue;
            }

            foreach (var token in tokens)
            {
                if (!ExplicitNoneTokens.Contains(token))
                    declared.Add(NormalizeToken(token));
            }
        }

        var declaredList = declared.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToArray();
        if (!hasExclusions)
            return new MealAllergenEvaluation(MealAllergenOutcome.Eligible, declaredList, []);

        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var exclusion in memberExclusions)
        {
            foreach (var allergen in declared)
            {
                if (MatchesAllergen(exclusion, allergen))
                    matched.Add(exclusion);
            }
        }

        if (matched.Count > 0)
        {
            return new MealAllergenEvaluation(
                MealAllergenOutcome.ContainsExcludedAllergen,
                declaredList,
                matched.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToArray());
        }

        if (hasUnknown)
        {
            return new MealAllergenEvaluation(MealAllergenOutcome.UnknownAllergenStatus, declaredList, []);
        }

        return new MealAllergenEvaluation(MealAllergenOutcome.Eligible, declaredList, []);
    }

    private static bool MatchesAllergen(string exclusion, string declared)
    {
        if (string.Equals(exclusion, declared, StringComparison.OrdinalIgnoreCase))
            return true;

        // Broader "nuts" exclusion covers both "peanuts" and "tree nuts".
        if (string.Equals(exclusion, "nuts", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(declared, "peanuts", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(declared, "tree nuts", StringComparison.OrdinalIgnoreCase)))
            return true;

        return false;
    }

    private static IReadOnlyList<string> SplitTokens(string value) =>
        value.Split([',', ';', '/', '|', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.StartsWith("contains ", StringComparison.OrdinalIgnoreCase) ? t[9..].Trim() : t)
            .Where(t => t.Length > 0)
            .ToArray();

    private static string NormalizeToken(string token) =>
        CanonicalAliases.TryGetValue(token, out var canonical) ? canonical : token.ToLowerInvariant();
}
