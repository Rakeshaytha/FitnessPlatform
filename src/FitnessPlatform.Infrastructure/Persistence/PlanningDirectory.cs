using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class PlanningDirectory(FitnessPlatformDbContext db) : ITrainerStore
{
    public Task<List<TrainerOption>> ReadAsync(string? search, bool availableOnly, int skip, int take, CancellationToken ct)
    {
        var query = db.Set<TrainerListing>().AsNoTracking();
        if (availableOnly) query = query.Where(item => item.Available);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(item => item.Name.Contains(search) || item.Specialties.Contains(search));
        return query.OrderBy(item => item.Name).ThenBy(item => item.Id).Skip(skip).Take(take)
            .Select(item => new TrainerOption(item.Id, item.Name, item.Specialties, item.ProfileUrl, item.Available)).ToListAsync(ct);
    }

    public async Task<TrainerListing?> FindAsync(Guid id, CancellationToken ct) => await db.Set<TrainerListing>().FindAsync([id], ct);

    public async Task SaveAsync(TrainerListing trainer, bool isNew, CancellationToken ct)
    {
        if (isNew) db.Add(trainer);
        await db.SaveChangesAsync(ct);
    }
}
