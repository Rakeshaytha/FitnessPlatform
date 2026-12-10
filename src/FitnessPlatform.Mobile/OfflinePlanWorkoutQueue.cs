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
    private static readonly SemaphoreSlim OfflinePlanWorkoutLock = new(1);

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

    internal async Task SyncOfflinePlanWorkoutsAsync(CancellationToken cancellationToken = default)
    {
        await OfflinePlanWorkoutLock.WaitAsync(cancellationToken);
        try
        {
            var drafts = await ReadPlanWorkoutsAsync();
            foreach (var draft in drafts.Where(item => item.FinishedAt.HasValue).ToArray())
            {
                if (cancellationToken.IsCancellationRequested) break;
                try
                {
                    await PostAsync<WorkoutSessionDetailResponse>($"{SessionsPath}/offline-finish", draft.Submission());
                    drafts.Remove(draft);
                    await WritePlanWorkoutsAsync(drafts);
                }
                catch (HttpRequestException error) when (!IsUnavailable(error) &&
                    error.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
                {
                    // Keep a rejected workout and its measurements on the device.
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            // A later reconnect or manual sync will retry the same immutable submission.
        }
        finally { OfflinePlanWorkoutLock.Release(); }
    }
}
