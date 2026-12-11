using System.Text.Json;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Administration;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class MarketPublishingStore(FitnessPlatformDbContext db, IAppPreferenceStore preferences)
{
    public static bool IsManaged(string? market) => market is "AE" or "IN";

    private static string Key(string market) => $"content-publishing-{market}";

    public async Task<MarketPublishingState> ReadAsync(string market, CancellationToken ct) =>
        await preferences.ReadAsync<MarketPublishingState>(Key(market), Guid.Empty, ct)
        ?? new MarketPublishingState(market, true, true, true);

    public async Task<MarketPublishingAudit[]> ReadAuditAsync(string market, CancellationToken ct)
    {
        var prefix = $"publishing-audit-{market}-";
        var values = await db.Set<FitnessPlatform.Domain.Entities.AppPreference>().AsNoTracking()
            .Where(row => row.Category.StartsWith(prefix)).OrderByDescending(row => row.Category)
            .ThenByDescending(row => row.OwnerId).Take(20).Select(row => row.Value).ToListAsync(ct);
        return values.Select(value => JsonSerializer.Deserialize<MarketPublishingAudit>(value)!).ToArray();
    }

    public async Task<MarketPublishingState> UpdateAsync(string market, bool exercises, bool templates,
        bool nutrition, Guid officerId, DateTimeOffset now, CancellationToken ct)
    {
        var before = await ReadAsync(market, ct);
        if (before.Exercises == exercises && before.WorkoutTemplates == templates && before.Nutrition == nutrition)
            return before;

        var after = new MarketPublishingState(market, exercises, templates, nutrition, now);
        await preferences.SaveAsync(Key(market), Guid.Empty, after, ct);
        await preferences.SaveAsync($"publishing-audit-{market}-{now.UtcTicks:D19}", Guid.NewGuid(),
            new MarketPublishingAudit(officerId, before, after), ct);
        return after;
    }

    public async Task<bool> AllowsTemplatesAsync(Guid profileId, CancellationToken ct)
    {
        var market = await db.UserProfiles.AsNoTracking().Where(profile => profile.Id == profileId)
            .Select(profile => profile.CountryCode).SingleOrDefaultAsync(ct);
        return !IsManaged(market) || (await ReadAsync(market!, ct)).WorkoutTemplates;
    }
}
