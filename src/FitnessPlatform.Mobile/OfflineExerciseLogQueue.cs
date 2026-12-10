using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi
{
    private static readonly SemaphoreSlim ExerciseQueueLock = new(1);
    private readonly string exerciseQueueKey = MemberStorageKey(accessToken, "queued-exercise-logs");
    private readonly string attemptedExerciseQueueKey = MemberStorageKey(accessToken, "attempted-exercise-logs");
    private readonly string exerciseIssuesKey = MemberStorageKey(accessToken, "exercise-log-issues");

    internal async Task<IReadOnlyList<PendingExerciseLog>> PendingExerciseLogsAsync()
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var attempted = await ReadAttemptsAsync();
            var issues = await ReadExerciseIssuesAsync();
            return (await ReadExerciseQueueAsync()).Select(entry =>
                new PendingExerciseLog(entry, !attempted.Contains(entry.EntryId),
                    issues.GetValueOrDefault(entry.EntryId))).ToArray();
        }
        finally { ExerciseQueueLock.Release(); }
    }

    internal async Task<bool> ChangePendingExerciseAsync(LogExerciseRequest original, LogExerciseRequest? replacement)
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var queue = await ReadExerciseQueueAsync();
            var index = queue.FindIndex(entry => entry.EntryId == original.EntryId);
            if (index < 0 || (await ReadAttemptsAsync()).Contains(original.EntryId) ||
                !queue[index].Sets.SequenceEqual(original.Sets)) return false;

            if (replacement is null) queue.RemoveAt(index);
            else queue[index] = original with { Sets = replacement.Sets };
            await WriteExerciseQueueAsync(queue);
            return true;
        }
        finally { ExerciseQueueLock.Release(); }
    }

    internal async Task<bool> RetryPendingExerciseAsync(Guid entryId)
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var queue = await ReadExerciseQueueAsync();
            var entry = queue.FirstOrDefault(item => item.EntryId == entryId);
            if (entry is null) return false;
            try
            {
                await SendExerciseLogAsync(queue, entry);
                return true;
            }
            catch (HttpRequestException error) when (OfflineSyncPolicy.RequiresUserResolution(error.StatusCode))
            {
                await RecordExerciseIssueAsync(entry.EntryId, error);
                return false;
            }
        }
        finally { ExerciseQueueLock.Release(); }
    }

    internal async Task DiscardPendingExerciseAsync(Guid entryId)
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var queue = await ReadExerciseQueueAsync();
            if (queue.RemoveAll(item => item.EntryId == entryId) > 0)
                await WriteExerciseQueueAsync(queue);
            var attempted = await ReadAttemptsAsync();
            if (attempted.Remove(entryId))
                await SecureStorage.Default.SetAsync(attemptedExerciseQueueKey, JsonSerializer.Serialize(attempted));
            var issues = await ReadExerciseIssuesAsync();
            if (issues.Remove(entryId))
                await WriteExerciseIssuesAsync(issues);
        }
        finally { ExerciseQueueLock.Release(); }
    }

    private async Task<HashSet<Guid>> ReadAttemptsAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(attemptedExerciseQueueKey);
        return saved is null ? [] : JsonSerializer.Deserialize<HashSet<Guid>>(saved) ?? [];
    }

    internal sealed record PendingExerciseLog(LogExerciseRequest Entry, bool CanChange, OfflineSyncIssue? Issue = null);


    internal async Task<WorkoutSessionDetailResponse?> SaveExerciseLogAsync(LogExerciseRequest request)
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var queue = await ReadExerciseQueueAsync();
            var entry = queue.FirstOrDefault(item => item.EntryId == request.EntryId);
            if (entry is null)
            {
                entry = request with { RecordedAt = DateTimeOffset.UtcNow };
                queue.Add(entry);
                await WriteExerciseQueueAsync(queue);
            }

            if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
                return null;

            try
            {
                return await SendExerciseLogAsync(queue, entry);
            }
            catch (HttpRequestException error) when (IsUnavailable(error))
            {
                return null;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
            {
                // The server rejected this foreground save. Keep the editor available for correction.
                queue.Remove(entry);
                await WriteExerciseQueueAsync(queue);
                throw;
            }
        }
        finally
        {
            ExerciseQueueLock.Release();
        }
    }

    private async Task<bool> SyncExerciseLogsAsync(bool includeQuarantined = true, CancellationToken cancellationToken = default)
    {
        await ExerciseQueueLock.WaitAsync(cancellationToken);
        var hadTransientFailure = false;
        try
        {
            var queue = await ReadExerciseQueueAsync();
            var issues = await ReadExerciseIssuesAsync();
            foreach (var entry in queue.ToArray())
            {
                if (cancellationToken.IsCancellationRequested) break;
                if (!includeQuarantined && issues.ContainsKey(entry.EntryId)) continue;
                try
                {
                    await SendExerciseLogAsync(queue, entry);
                }
                catch (HttpRequestException error) when (OfflineSyncPolicy.RequiresUserResolution(error.StatusCode))
                {
                    await RecordExerciseIssueAsync(entry.EntryId, error);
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
        finally
        {
            ExerciseQueueLock.Release();
        }
        return hadTransientFailure;
    }

    private async Task<List<LogExerciseRequest>> ReadExerciseQueueAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(exerciseQueueKey);
        return saved is null ? [] : JsonSerializer.Deserialize<List<LogExerciseRequest>>(saved) ?? [];
    }

    private Task WriteExerciseQueueAsync(List<LogExerciseRequest> queue) =>
        SecureStorage.Default.SetAsync(exerciseQueueKey, JsonSerializer.Serialize(queue));

    private async Task<Dictionary<Guid, OfflineSyncIssue>> ReadExerciseIssuesAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(exerciseIssuesKey);
        return saved is null ? [] : JsonSerializer.Deserialize<Dictionary<Guid, OfflineSyncIssue>>(saved) ?? [];
    }

    private Task WriteExerciseIssuesAsync(Dictionary<Guid, OfflineSyncIssue> issues) =>
        SecureStorage.Default.SetAsync(exerciseIssuesKey, JsonSerializer.Serialize(issues));

    private async Task RecordExerciseIssueAsync(Guid entryId, HttpRequestException error)
    {
        var status = error.StatusCode ?? HttpStatusCode.BadRequest;
        var issues = await ReadExerciseIssuesAsync();
        issues[entryId] = new OfflineSyncIssue((int)status,
            OfflineSyncPolicy.DescribeIssue(status, error is WorkoutRequestException ? error.Message : null),
            DateTimeOffset.UtcNow);
        await WriteExerciseIssuesAsync(issues);
    }

    private async Task<WorkoutSessionDetailResponse> SendExerciseLogAsync(List<LogExerciseRequest> queue, LogExerciseRequest entry)
    {
        var attempted = await ReadAttemptsAsync();
        if (attempted.Add(entry.EntryId))
            await SecureStorage.Default.SetAsync(attemptedExerciseQueueKey, JsonSerializer.Serialize(attempted));

        var response = await PostAsync<WorkoutSessionDetailResponse>($"{SessionsPath}/log-exercise", entry);
        queue.Remove(entry);
        await WriteExerciseQueueAsync(queue);

        attempted.Remove(entry.EntryId);
        await SecureStorage.Default.SetAsync(attemptedExerciseQueueKey, JsonSerializer.Serialize(attempted));
        var issues = await ReadExerciseIssuesAsync();
        if (issues.Remove(entry.EntryId))
            await WriteExerciseIssuesAsync(issues);
        return response;
    }

    private static bool IsUnavailable(HttpRequestException error) =>
        OfflineSyncPolicy.IsTransientStatus(error.StatusCode);
}
