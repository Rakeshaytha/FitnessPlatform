using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi
{
    private readonly string historyQueueKey = MemberStorageKey(accessToken, "queued-workout-history");
    private readonly string historyIssuesKey = MemberStorageKey(accessToken, "workout-history-issues");
    private static readonly SemaphoreSlim HistoryQueueLock = new(1);

    internal sealed record PendingHistoryChange(OfflineWorkoutChange Change, OfflineSyncIssue? Issue = null);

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

    internal async Task<bool> SyncHistoryChangesAsync(bool includeQuarantined = true, CancellationToken cancellationToken = default)
    {
        await HistoryQueueLock.WaitAsync(cancellationToken);
        var hadTransientFailure = false;
        try
        {
            var queue = await ReadHistoryQueueAsync();
            var issues = await ReadHistoryIssuesAsync();
            foreach (var item in queue.ToArray())
            {
                if (cancellationToken.IsCancellationRequested) break;
                if (!includeQuarantined && issues.ContainsKey(item.SessionId)) continue;
                try
                {
                    await SendHistoryChangeAsync(item);
                    queue.Remove(item);
                    await SaveHistoryQueueAsync(queue);
                    if (issues.Remove(item.SessionId))
                        await SaveHistoryIssuesAsync(issues);
                }
                catch (HttpRequestException error) when (OfflineSyncPolicy.RequiresUserResolution(error.StatusCode))
                {
                    await RecordHistoryIssueAsync(item.SessionId, error);
                }
                catch (HttpRequestException error) when (IsUnavailable(error))
                {
                    hadTransientFailure = true;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    hadTransientFailure = true;
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            hadTransientFailure = true;
        }
        finally { HistoryQueueLock.Release(); }
        return hadTransientFailure;
    }

    internal async Task<bool> RetryHistoryChangeAsync(Guid sessionId)
    {
        await HistoryQueueLock.WaitAsync();
        try
        {
            var queue = await ReadHistoryQueueAsync();
            var item = queue.FirstOrDefault(change => change.SessionId == sessionId);
            if (item is null) return false;
            try
            {
                await SendHistoryChangeAsync(item);
                queue.Remove(item);
                await SaveHistoryQueueAsync(queue);
                var issues = await ReadHistoryIssuesAsync();
                if (issues.Remove(sessionId))
                    await SaveHistoryIssuesAsync(issues);
                return true;
            }
            catch (HttpRequestException error) when (OfflineSyncPolicy.RequiresUserResolution(error.StatusCode))
            {
                await RecordHistoryIssueAsync(sessionId, error);
                return false;
            }
        }
        finally { HistoryQueueLock.Release(); }
    }

    internal async Task DiscardHistoryChangeAsync(Guid sessionId)
    {
        await HistoryQueueLock.WaitAsync();
        try
        {
            var queue = await ReadHistoryQueueAsync();
            if (queue.RemoveAll(item => item.SessionId == sessionId) > 0)
                await SaveHistoryQueueAsync(queue);
            var issues = await ReadHistoryIssuesAsync();
            if (issues.Remove(sessionId))
                await SaveHistoryIssuesAsync(issues);
        }
        finally { HistoryQueueLock.Release(); }
    }

    internal async Task<IReadOnlyList<OfflineWorkoutChange>> PendingHistoryChangesAsync()
    {
        await HistoryQueueLock.WaitAsync();
        try { return await ReadHistoryQueueAsync(); }
        finally { HistoryQueueLock.Release(); }
    }

    internal async Task<IReadOnlyList<PendingHistoryChange>> PendingHistoryItemsAsync()
    {
        await HistoryQueueLock.WaitAsync();
        try
        {
            var issues = await ReadHistoryIssuesAsync();
            return (await ReadHistoryQueueAsync())
                .Select(item => new PendingHistoryChange(item, issues.GetValueOrDefault(item.SessionId)))
                .ToArray();
        }
        finally { HistoryQueueLock.Release(); }
    }

    private async Task<List<OfflineWorkoutChange>> ReadHistoryQueueAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(historyQueueKey);
        return saved is null ? [] : JsonSerializer.Deserialize<List<OfflineWorkoutChange>>(saved) ?? [];
    }

    private Task SaveHistoryQueueAsync(List<OfflineWorkoutChange> queue) =>
        SecureStorage.Default.SetAsync(historyQueueKey, JsonSerializer.Serialize(queue));

    private async Task<Dictionary<Guid, OfflineSyncIssue>> ReadHistoryIssuesAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(historyIssuesKey);
        return saved is null ? [] : JsonSerializer.Deserialize<Dictionary<Guid, OfflineSyncIssue>>(saved) ?? [];
    }

    private Task SaveHistoryIssuesAsync(Dictionary<Guid, OfflineSyncIssue> issues) =>
        SecureStorage.Default.SetAsync(historyIssuesKey, JsonSerializer.Serialize(issues));

    private async Task RecordHistoryIssueAsync(Guid sessionId, HttpRequestException error)
    {
        var status = error.StatusCode ?? HttpStatusCode.Conflict;
        var issues = await ReadHistoryIssuesAsync();
        issues[sessionId] = new OfflineSyncIssue((int)status,
            OfflineSyncPolicy.DescribeIssue(status, error is WorkoutRequestException ? error.Message : null),
            DateTimeOffset.UtcNow);
        await SaveHistoryIssuesAsync(issues);
    }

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
