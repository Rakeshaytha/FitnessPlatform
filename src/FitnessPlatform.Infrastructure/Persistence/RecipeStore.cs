using System.Data;
using FitnessPlatform.Application.Recipes;
using FitnessPlatform.Contracts.Recipes;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class RecipeStore(FitnessPlatformDbContext db) : IRecipeStore
{
    public Task<List<RecipeOption>> ReadAsync(string? cuisine, string? diet, bool publishedOnly, int skip, int take, CancellationToken ct)
    {
        var query = db.Set<Recipe>().AsNoTracking();
        if (publishedOnly) query = query.Where(item => item.Published);
        if (!string.IsNullOrEmpty(cuisine)) query = query.Where(item => item.CuisineCode == cuisine);
        if (!string.IsNullOrEmpty(diet)) query = query.Where(item => item.DietCode == diet ||
            (diet == "vegetarian" && item.DietCode == "vegan"));
        return query.OrderBy(item => item.Name).ThenBy(item => item.Id).Skip(skip).Take(take)
            .Select(item => new RecipeOption(item.Id, item.Name, item.CuisineCode, item.DietCode,
                item.Source, item.ExternalId, item.SourceUrl, item.Published)).ToListAsync(ct);
    }

    public Task<string?> ResolveCodeAsync(string category, string value, CancellationToken ct)
    {
        var key = value.Trim().ToUpperInvariant();
        return db.Set<MasterOption>().AsNoTracking().Where(item => item.Category == category && item.IsActive &&
            (item.Code.ToUpper() == key || item.Value.ToUpper() == key))
            .OrderBy(item => item.Code).Select(item => item.Code).FirstOrDefaultAsync(ct);
    }

    public async Task<RecipeImportResult> ImportAsync(string source, IReadOnlyList<ImportRecipe> items, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var ids = items.Select(item => item.ExternalId).ToArray();
        var existing = (await db.Set<Recipe>().Where(item => item.Source == source && ids.Contains(item.ExternalId))
            .Select(item => item.ExternalId).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pending = items.Where(item => !existing.Contains(item.ExternalId)).Select(item => new Recipe
        {
            Name = item.Name, CuisineCode = item.CuisineCode, Source = source,
            ExternalId = item.ExternalId, SourceUrl = item.SourceUrl
        }).ToList();
        db.AddRange(pending);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(pending.Count, existing.Count);
    }

    public async Task<bool> ReviewAsync(Guid id, string dietCode, bool published, CancellationToken ct)
    {
        var recipe = await db.Set<Recipe>().FindAsync([id], ct);
        if (recipe is null) return false;
        recipe.DietCode = dietCode;
        recipe.Published = published;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
