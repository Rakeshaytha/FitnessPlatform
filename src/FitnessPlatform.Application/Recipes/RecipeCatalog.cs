using FitnessPlatform.Contracts.Recipes;

namespace FitnessPlatform.Application.Recipes;

public interface IMasterDataSource<T>
{
    string Source { get; }
    Task<IReadOnlyList<T>> ReadAsync(string category, CancellationToken ct);
}

public interface IRecipeStore
{
    Task<List<RecipeOption>> ReadAsync(string? cuisine, string? diet, bool publishedOnly, int skip, int take, CancellationToken ct);
    Task<string?> ResolveCodeAsync(string category, string value, CancellationToken ct);
    Task<RecipeImportResult> ImportAsync(string source, IReadOnlyList<ImportRecipe> items, CancellationToken ct);
    Task<bool> ReviewAsync(Guid id, string dietCode, bool published, CancellationToken ct);
}

public sealed class RecipeCatalog(IRecipeStore store, IMasterDataSource<ImportRecipe> provider)
{
    public Task<List<RecipeOption>> ReadAsync(string? cuisine, string? diet, bool publishedOnly, int page, CancellationToken ct) =>
        store.ReadAsync(cuisine?.Trim().ToLowerInvariant(), diet?.Trim().ToLowerInvariant(), publishedOnly, (page - 1) * 50, 50, ct);

    public async Task<List<RecipeOption>> ForPreferencesAsync(string cuisine, string diet, CancellationToken ct)
    {
        var cuisineCode = await store.ResolveCodeAsync("cuisine", cuisine, ct);
        var dietCode = await store.ResolveCodeAsync("diet-type", diet, ct);
        if (cuisineCode is null || dietCode is null) return [];
        return await store.ReadAsync(cuisineCode == "no-preference" ? null : cuisineCode,
            dietCode == "no-preference" ? null : dietCode, true, 0, 50, ct);
    }

    public async Task<RecipeImportResult?> ImportProviderAsync(string cuisine, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cuisine)) return null;
        var code = await store.ResolveCodeAsync("cuisine", cuisine, ct);
        if (code is null) return null;
        var items = await provider.ReadAsync(code, ct);
        return items.Count == 0 ? new(0, 0) : await ImportAsync(new(provider.Source, items), ct);
    }

    public async Task<RecipeImportResult?> ImportAsync(RecipeImportBatch batch, CancellationToken ct)
    {
        var source = batch.Source?.Trim().ToLowerInvariant();
        if (source is not { Length: > 0 and <= 50 } || source.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ||
            batch.Items is not { Count: > 0 and <= 100 }) return null;

        var items = new List<ImportRecipe>();
        var known = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in batch.Items)
        {
            if (item is null || item.ExternalId?.Trim() is not { Length: > 0 and <= 180 } id ||
                item.Name?.Trim() is not { Length: > 0 and <= 180 } name ||
                item.CuisineCode?.Trim() is not { Length: > 0 and <= 50 } cuisine ||
                item.SourceUrl?.Trim() is not { Length: > 0 and <= 1000 } url ||
                !Uri.TryCreate(url, UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrWhiteSpace(link.Host) || !string.IsNullOrEmpty(link.UserInfo)) return null;

            if (!known.TryGetValue(cuisine, out var code))
                known[cuisine] = code = await store.ResolveCodeAsync("cuisine", cuisine, ct);
            if (code is null or "no-preference" or "other") return null;
            items.Add(new(id, name, code, url));
        }
        if (items.Select(item => item.ExternalId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count) return null;
        return await store.ImportAsync(source, items, ct);
    }

    public async Task<bool?> ReviewAsync(Guid id, ReviewRecipe review, CancellationToken ct)
    {
        var code = string.IsNullOrWhiteSpace(review.DietCode)
            ? null : await store.ResolveCodeAsync("diet-type", review.DietCode, ct);
        if (code is null or "no-preference" or "other") return null;
        return await store.ReviewAsync(id, code, review.Published, ct);
    }
}
