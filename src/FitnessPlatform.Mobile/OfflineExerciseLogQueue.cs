using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi
{
    private static readonly SemaphoreSlim ExerciseQueueLock = new(1);
    private readonly string exerciseQueueKey = MemberStorageKey(accessToken, "queued-exercise-logs");
    private readonly string attemptedExerciseQueueKey = MemberStorageKey(accessToken, "attempted-exercise-logs");

    internal async Task<IReadOnlyList<PendingExerciseLog>> PendingExerciseLogsAsync()
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var attempted = await ReadAttemptsAsync();
            return (await ReadExerciseQueueAsync()).Select(entry =>
                new PendingExerciseLog(entry, !attempted.Contains(entry.EntryId))).ToArray();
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

    private async Task<HashSet<Guid>> ReadAttemptsAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(attemptedExerciseQueueKey);
        return saved is null ? [] : JsonSerializer.Deserialize<HashSet<Guid>>(saved) ?? [];
    }

    internal sealed record PendingExerciseLog(LogExerciseRequest Entry, bool CanChange);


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

    private async Task SyncExerciseLogsAsync()
    {
        await ExerciseQueueLock.WaitAsync();
        try
        {
            var queue = await ReadExerciseQueueAsync();
            foreach (var entry in queue.ToArray())
            {
                try
                {
                    await SendExerciseLogAsync(queue, entry);
                }
                catch (HttpRequestException error) when (!IsUnavailable(error) &&
                    error.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
                {
                    // Preserve records that need attention and continue with other queued entries.
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Reconnect or sign-in will retry the durable queue.
        }
        finally
        {
            ExerciseQueueLock.Release();
        }
    }

    private async Task<List<LogExerciseRequest>> ReadExerciseQueueAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(exerciseQueueKey);
        return saved is null ? [] : JsonSerializer.Deserialize<List<LogExerciseRequest>>(saved) ?? [];
    }

    private Task WriteExerciseQueueAsync(List<LogExerciseRequest> queue) =>
        SecureStorage.Default.SetAsync(exerciseQueueKey, JsonSerializer.Serialize(queue));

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
        return response;
    }

    private static bool IsUnavailable(HttpRequestException error) =>
        error.StatusCode is null || (int)error.StatusCode.Value >= 500 || error.StatusCode == HttpStatusCode.TooManyRequests;
}
