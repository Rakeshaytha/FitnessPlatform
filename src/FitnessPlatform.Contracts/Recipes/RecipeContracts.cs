namespace FitnessPlatform.Contracts.Recipes;

public sealed record RecipeOption(Guid Id, string Name, string CuisineCode, string? DietCode,
    string Source, string ExternalId, string SourceUrl, bool Published);
public sealed record ImportRecipe(string ExternalId, string Name, string CuisineCode, string SourceUrl);
public sealed record RecipeImportBatch(string Source, IReadOnlyList<ImportRecipe> Items);
public sealed record ReviewRecipe(string DietCode, bool Published);
public sealed record RecipeImportResult(int Added, int Existing);
