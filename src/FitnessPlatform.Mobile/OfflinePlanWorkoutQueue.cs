using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed record OfflinePlanWorkoutDraft(Guid SessionId, Guid AssignmentId, Guid PlanId, int PlanVersion,
    Guid DayId, string DayName, string TimeZoneId, DateTimeOffset StartedAt,
    IReadOnlyList<OfflineWorkoutExerciseLog> Exercises, DateTimeOffset? FinishedAt = null)
{
    internal FinishOfflineWorkoutRequest Submission() =>
        new(SessionId, AssignmentId, PlanId, PlanVersion, DayId, TimeZoneId, StartedAt, FinishedAt!.Value, Exercises);
}

internal sealed partial class MemberTrainingApi
{
    private readonly string offlinePlanWorkoutKey = MemberStorageKey(accessToken, "offline-plan-workouts");
    private readonly string offlinePlanIssuesKey = MemberStorageKey(accessToken, "offline-plan-workout-issues");
    private static readonly SemaphoreSlim OfflinePlanWorkoutLock = new(1);

    internal sealed record PendingPlanWorkout(OfflinePlanWorkoutDraft Draft, OfflineSyncIssue? Issue = null);

    internal async Task<OfflinePlanWorkoutDraft> OpenOfflinePlanWorkoutAsync(OfflineTrainingPlan plan, OfflineTrainingDay day)
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            var existing = drafts.FirstOrDefault(item => item.AssignmentId == plan.AssignmentId && item.DayId == day.Id && item.PlanVersion == plan.Version);
            if (existing is not null) return existing;
            var draft = new OfflinePlanWorkoutDraft(Guid.NewGuid(), plan.AssignmentId, plan.PlanId, plan.Version,
                day.Id, day.Name, TimeZoneInfo.Local.Id, DateTimeOffset.UtcNow, []);
            drafts.Add(draft);
            await WritePlanWorkoutsAsync(drafts);
            return draft;
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    internal async Task<OfflinePlanWorkoutDraft> AddOfflinePlanSetAsync(Guid sessionId, Guid exerciseId, LoggedExerciseSet set)
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            var draft = GetUnfinished(drafts, sessionId);
            var entries = draft.Exercises.ToList();
            var index = entries.FindIndex(item => item.PlanExerciseId == exerciseId);
            if (index < 0) entries.Add(new(exerciseId, [set]));
            else
            {
                var exercise = entries[index];
                if (exercise.Sets.Count >= 50) throw new InvalidOperationException("This exercise already has 50 logged sets.");
                entries[index] = exercise with { Sets = [..exercise.Sets, set] };
            }
            var updated = draft with { Exercises = entries };
            drafts[drafts.IndexOf(draft)] = updated;
            await WritePlanWorkoutsAsync(drafts);
            return updated;
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    internal async Task FinishOfflinePlanWorkoutAsync(Guid sessionId)
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            var draft = GetUnfinished(drafts, sessionId);
            if (draft.Exercises.Count == 0) throw new InvalidOperationException("Log at least one set before finishing.");
            drafts[drafts.IndexOf(draft)] = draft with { FinishedAt = DateTimeOffset.UtcNow };
            await WritePlanWorkoutsAsync(drafts);
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    internal async Task<IReadOnlyList<OfflinePlanWorkoutDraft>> PendingPlanWorkoutsAsync()
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try { return (await ReadPlanWorkoutsAsync()).Where(item => item.FinishedAt.HasValue).ToArray(); }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    internal async Task<IReadOnlyList<PendingPlanWorkout>> PendingPlanWorkoutItemsAsync()
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try
        {
            var issues = await ReadPlanWorkoutIssuesAsync();
            return (await ReadPlanWorkoutsAsync())
                .Where(item => item.FinishedAt.HasValue)
                .Select(item => new PendingPlanWorkout(item, issues.GetValueOrDefault(item.SessionId)))
                .ToArray();
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    internal async Task<bool> RetryOfflinePlanWorkoutAsync(Guid sessionId)
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            var draft = drafts.FirstOrDefault(item => item.SessionId == sessionId && item.FinishedAt.HasValue);
            if (draft is null) return false;
            try
            {
                await PostAsync<WorkoutSessionDetailResponse>($"{SessionsPath}/offline-finish", draft.Submission());
                drafts.Remove(draft);
                await WritePlanWorkoutsAsync(drafts);
                var issues = await ReadPlanWorkoutIssuesAsync();
                if (issues.Remove(sessionId))
                    await WritePlanWorkoutIssuesAsync(issues);
                return true;
            }
            catch (HttpRequestException error) when (OfflineSyncPolicy.RequiresUserResolution(error.StatusCode))
            {
                await RecordPlanWorkoutIssueAsync(sessionId, error);
                return false;
            }
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    internal async Task DiscardOfflinePlanWorkoutAsync(Guid sessionId)
    {
        await OfflinePlanWorkoutLock.WaitAsync();
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            if (drafts.RemoveAll(item => item.SessionId == sessionId) > 0)
                await WritePlanWorkoutsAsync(drafts);
            var issues = await ReadPlanWorkoutIssuesAsync();
            if (issues.Remove(sessionId))
                await WritePlanWorkoutIssuesAsync(issues);
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }

    private static OfflinePlanWorkoutDraft GetUnfinished(List<OfflinePlanWorkoutDraft> drafts, Guid id) =>
        drafts.FirstOrDefault(item => item.SessionId == id && item.FinishedAt is null)
            ?? throw new InvalidOperationException("This offline workout has already been finished.");

    private async Task<List<OfflinePlanWorkoutDraft>> ReadPlanWorkoutsAsync()
    {
        var data = await SecureStorage.Default.GetAsync(offlinePlanWorkoutKey);
        return data is null ? [] : JsonSerializer.Deserialize<List<OfflinePlanWorkoutDraft>>(data) ?? [];
    }

    private Task WritePlanWorkoutsAsync(List<OfflinePlanWorkoutDraft> drafts) =>
        SecureStorage.Default.SetAsync(offlinePlanWorkoutKey, JsonSerializer.Serialize(drafts));

    private async Task<Dictionary<Guid, OfflineSyncIssue>> ReadPlanWorkoutIssuesAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(offlinePlanIssuesKey);
        return saved is null ? [] : JsonSerializer.Deserialize<Dictionary<Guid, OfflineSyncIssue>>(saved) ?? [];
    }

    private Task WritePlanWorkoutIssuesAsync(Dictionary<Guid, OfflineSyncIssue> issues) =>
        SecureStorage.Default.SetAsync(offlinePlanIssuesKey, JsonSerializer.Serialize(issues));

    private async Task RecordPlanWorkoutIssueAsync(Guid sessionId, HttpRequestException error)
    {
        var status = error.StatusCode ?? HttpStatusCode.Conflict;
        var issues = await ReadPlanWorkoutIssuesAsync();
        issues[sessionId] = new OfflineSyncIssue((int)status,
            OfflineSyncPolicy.DescribeIssue(status, error is WorkoutRequestException ? error.Message : null),
            DateTimeOffset.UtcNow);
        await WritePlanWorkoutIssuesAsync(issues);
    }

    internal async Task<bool> SyncOfflinePlanWorkoutsAsync(bool includeQuarantined = true, CancellationToken cancellationToken = default)
    {
        await OfflinePlanWorkoutLock.WaitAsync(cancellationToken);
        var hadTransientFailure = false;
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            var issues = await ReadPlanWorkoutIssuesAsync();
            foreach (var draft in drafts.Where(item => item.FinishedAt.HasValue).ToArray())
            {
                if (cancellationToken.IsCancellationRequested) break;
                if (!includeQuarantined && issues.ContainsKey(draft.SessionId)) continue;
                try
                {
                    await PostAsync<WorkoutSessionDetailResponse>($"{SessionsPath}/offline-finish", draft.Submission());
                    drafts.Remove(draft);
                    await WritePlanWorkoutsAsync(drafts);
                    if (issues.Remove(draft.SessionId))
                        await WritePlanWorkoutIssuesAsync(issues);
                }
                catch (HttpRequestException error) when (OfflineSyncPolicy.RequiresUserResolution(error.StatusCode))
                {
                    await RecordPlanWorkoutIssueAsync(draft.SessionId, error);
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
        finally { OfflinePlanWorkoutLock.Release(); }
        return hadTransientFailure;
    }
}
