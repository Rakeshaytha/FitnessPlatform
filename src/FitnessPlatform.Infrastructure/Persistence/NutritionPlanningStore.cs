using FitnessPlatform.Application.Nutrition;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class NutritionPlanningStore(FitnessPlatformDbContext db) : INutritionPlanningStore
{
    public async Task<IReadOnlyList<NutritionSample>> SearchAsync(string? cuisine, string? diet, int? minimum, int? maximum,
        int page, CancellationToken ct)
    {
        var query = db.Set<MealTemplate>().AsNoTracking().Where(item => item.Published);
        if (!string.IsNullOrWhiteSpace(cuisine)) query = query.Where(item => item.Cuisine == cuisine);
        if (!string.IsNullOrWhiteSpace(diet)) query = query.Where(item => item.DietType == diet);
        if (minimum.HasValue) query = query.Where(item => item.DailyCalories >= minimum);
        if (maximum.HasValue) query = query.Where(item => item.DailyCalories <= maximum);
        return await Samples(query.OrderBy(item => item.Name).ThenBy(item => item.Id).Skip((page - 1) * 25).Take(25)).ToListAsync(ct);
    }

    public Task<NutritionSample?> FindSampleAsync(Guid id, CancellationToken ct) =>
        Samples(db.Set<MealTemplate>().AsNoTracking().Where(item => item.Id == id && item.Published)).SingleOrDefaultAsync(ct);

    private static IQueryable<NutritionSample> Samples(IQueryable<MealTemplate> query) =>
        query.Select(item => new NutritionSample(item.Id, item.Name, item.Cuisine, item.DietType, item.DailyCalories, item.Schedule));

    public async Task<IReadOnlyList<NutritionProfessionalOption>> ProfessionalsAsync(string? search, bool publicOnly, CancellationToken ct)
    {
        var query = db.Set<NutritionProfessional>().AsNoTracking();
        if (publicOnly) query = query.Where(item => item.Verified && item.Available);
        if (!string.IsNullOrEmpty(search)) query = query.Where(item => item.Name.Contains(search) || item.Specialty.Contains(search) ||
            item.Language.Contains(search) || item.Location.Contains(search));
        return await query.OrderBy(item => item.Name).ThenBy(item => item.Id).Take(100)
            .Select(item => new NutritionProfessionalOption(item.Id, item.Name, item.Specialty, item.Language, item.Location,
                publicOnly ? "" : item.Credential, item.Verified, item.Available)).ToListAsync(ct);
    }

    public async Task<NutritionProfessional?> FindProfessionalAsync(Guid id, CancellationToken ct) =>
        await db.Set<NutritionProfessional>().FindAsync([id], ct);

    public async Task<IReadOnlyList<NutritionDraft>> DraftsAsync(Guid profileId, CancellationToken ct) =>
        await db.Set<NutritionDraft>().AsNoTracking().Include(item => item.Professional).Where(item => item.ProfileId == profileId)
            .OrderByDescending(item => item.CreatedAtUtc).ThenBy(item => item.Id).ToListAsync(ct);

    public Task<NutritionDraft?> FindDraftAsync(Guid id, Guid? profileId, CancellationToken ct) =>
        db.Set<NutritionDraft>().SingleOrDefaultAsync(item => item.Id == id && (!profileId.HasValue || item.ProfileId == profileId), ct);

    public async Task<IReadOnlyList<NutritionDraft>> ReviewsAsync(CancellationToken ct) =>
        await db.Set<NutritionDraft>().AsNoTracking().Include(item => item.Professional)
            .Where(item => item.Status == "Review requested").OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id).Take(100).ToListAsync(ct);

    public void Add(object entity) => db.Add(entity);
    public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
}
