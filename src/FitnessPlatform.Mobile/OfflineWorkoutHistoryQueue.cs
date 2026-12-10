using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi
{
    private readonly string historyQueueKey = MemberStorageKey(accessToken, "queued-workout-history");
    private static readonly SemaphoreSlim HistoryQueueLock = new(1);

    internal async Task<T> ReadCachedWorkoutAsync<T>(string path) where T : class
    {
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path)));
        try
        {
            RequireWorkoutConnectivity();
            var value = await GetAsync<T>(path);
            await StorePlanSnapshotAsync(key, value);
            return value;
        }
        catch (Exception error) when (error is HttpRequestException { StatusCode: null } or TaskCanceledException)
        {
            var cached = await ReadPlanSnapshotAsync<T>(key);
            if (cached is not null) return cached;
            throw;
        }
    }

    internal async Task<bool> QueueHistoryChangeAsync(OfflineWorkoutChange change)
    {
        await HistoryQueueLock.WaitAsync();
        try
        {
            var queue = await ReadHistoryQueueAsync();
            if (queue.Any(item => item.SessionId == change.SessionId))
                throw new WorkoutRequestException("Sync the existing change to this workout first.", HttpStatusCode.Conflict);
            queue.Add(change);
            await SaveHistoryQueueAsync(queue);

            if (Connectivity.Current.NetworkAccess == NetworkAccess.None) return false;
            try
            {
                await SendHistoryChangeAsync(change);
                queue.Remove(change);
                await SaveHistoryQueueAsync(queue);
                return true;
            }
            catch (HttpRequestException error) when (IsUnavailable(error)) { return false; }
            catch (OperationCanceledException) { return false; }
        }
        finally { HistoryQueueLock.Release(); }
    }

    internal async Task SyncHistoryChangesAsync()
    {
        await HistoryQueueLock.WaitAsync();
        try
        {
            var queue = await ReadHistoryQueueAsync();
            foreach (var item in queue.ToArray())
            {
                try
                {
                    await SendHistoryChangeAsync(item);
                    queue.Remove(item);
                    await SaveHistoryQueueAsync(queue);
                }
                catch (HttpRequestException error) when (!IsUnavailable(error) &&
                    error.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized))
                {
                    // Retain rejected or stale drafts for user review.
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Retry on reconnect.
        }
        finally { HistoryQueueLock.Release(); }
    }

    internal async Task<IReadOnlyList<OfflineWorkoutChange>> PendingHistoryChangesAsync()
    {
        await HistoryQueueLock.WaitAsync();
        try { return await ReadHistoryQueueAsync(); }
        finally { HistoryQueueLock.Release(); }
    }

    private async Task<List<OfflineWorkoutChange>> ReadHistoryQueueAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(historyQueueKey);
        return saved is null ? [] : JsonSerializer.Deserialize<List<OfflineWorkoutChange>>(saved) ?? [];
    }

    private Task SaveHistoryQueueAsync(List<OfflineWorkoutChange> queue) =>
        SecureStorage.Default.SetAsync(historyQueueKey, JsonSerializer.Serialize(queue));

    private async Task SendHistoryChangeAsync(OfflineWorkoutChange change)
    {
        if (change.IsDelete)
        {
            await PostAsync(change.Path, new DeleteManualWorkoutRequest(change.RowVersion));
            return;
        }

        try
        {
            await PatchAsync<WorkoutSessionDetailResponse>(change.Path,
                new CorrectCompletedSetDurationRequest(change.DurationSeconds!.Value, change.RowVersion));
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Conflict)
        {
            if (!change.AlreadyApplied(await GetAsync<WorkoutSessionDetailResponse>(change.SessionPath))) throw;
        }
    }
}
