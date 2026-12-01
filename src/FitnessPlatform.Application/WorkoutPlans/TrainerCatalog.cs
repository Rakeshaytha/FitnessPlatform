using FitnessPlatform.Application.MasterData;
using FitnessPlatform.Contracts;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public sealed record ImportTrainer(string Name, string Specialties, string ProfileUrl);

public interface ITrainerStore
{
    Task<List<TrainerOption>> ReadAsync(string? search, bool availableOnly, int skip, int take, CancellationToken ct);
    Task<TrainerListing?> FindAsync(Guid id, CancellationToken ct);
    Task SaveAsync(TrainerListing trainer, bool isNew, CancellationToken ct);
}

public sealed class TrainerCatalog(ITrainerStore store) : IPlanningDirectory
{
    public const string InvalidTrainer = "Provide a name, specialties, and a public HTTPS profile or contact link.";

    public Task<List<TrainerOption>> ListAvailableAsync(CancellationToken ct) => store.ReadAsync(null, true, 0, 30, ct);

    public Task<List<TrainerOption>> ReadAsync(string? search, bool availableOnly, int page, CancellationToken ct) =>
        store.ReadAsync(search?.Trim(), availableOnly, (page - 1) * 50, 50, ct);

    public Task<List<TrainerOption>> ListAllAsync(CancellationToken ct) => store.ReadAsync(null, false, 0, int.MaxValue, ct);

    public async Task<MasterImportResult?> ImportAsync(MasterImportBatch<ImportTrainer> batch, CancellationToken ct)
    {
        if (!MasterImportIdentity.IsValid(batch)) return null;
        var added = 0;
        foreach (var item in batch.Items)
        {
            var id = MasterImportIdentity.Create(batch.Source, item.ExternalId);
            if (await store.FindAsync(id, ct) is not null) continue;
            var value = item.Value;
            var trainer = new TrainerListing { Id = id };
            if (!Apply(trainer, value.Name, value.Specialties, value.ProfileUrl, false)) return null;
            await store.SaveAsync(trainer, true, ct);
            added++;
        }
        return new(added, batch.Items.Count - added);
    }

    public async Task<bool?> SaveAsync(TrainerOption input, CancellationToken ct)
    {
        var isNew = input.Id == Guid.Empty;
        var item = isNew ? new TrainerListing() : await store.FindAsync(input.Id, ct);
        if (item is null) return false;
        if (!Apply(item, input.Name, input.Specialties, input.ProfileUrl, input.Available)) return null;
        await store.SaveAsync(item, isNew, ct);
        return true;
    }

    private static bool Apply(TrainerListing item, string name, string specialties, string profileUrl, bool available)
    {
        if (name?.Trim() is not { Length: > 0 and <= 150 } title ||
            specialties?.Trim() is not { Length: > 0 and <= 500 } skills ||
            profileUrl?.Trim() is not { Length: > 0 and <= 1000 } url ||
            !Uri.TryCreate(url, UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(link.UserInfo) || link.AbsoluteUri.Length > 1000) return false;

        item.Name = title;
        item.Specialties = skills;
        item.ProfileUrl = link.AbsoluteUri;
        item.Available = available;
        return true;
    }
}
