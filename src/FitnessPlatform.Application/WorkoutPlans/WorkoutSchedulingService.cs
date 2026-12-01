using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Application.WorkoutPlans;

public interface IAppPreferenceStore
{
    Task<T?> ReadAsync<T>(string category, Guid ownerId, CancellationToken ct) where T : class;
    Task SaveAsync<T>(string category, Guid ownerId, T value, CancellationToken ct) where T : class;
    Task<SchedulePlan?> ReadPlanAsync(Guid userId, Guid assignmentId, CancellationToken ct);
    Task<IReadOnlyList<ScheduleLog>> ReadScheduleLogsAsync(Guid assignmentId, DateOnly from, DateOnly to, CancellationToken ct);
}

public sealed record SchedulePlan(DateOnly Start, DateOnly End, IReadOnlyList<ScheduleDay> Days);
public sealed record ScheduleDay(Guid Id, string Name);
public sealed record ScheduleLog(Guid DayId, DateOnly Date);

public sealed class WorkoutSchedulingService(IAppPreferenceStore store, TimeProvider clock)
{
    private const string PolicyKey = "workout-scheduling-policy";
    private const string ScheduleKey = "workout-schedule";

    public async Task<SchedulingPolicy> PolicyAsync(CancellationToken ct) =>
        await store.ReadAsync<SchedulingPolicy>(PolicyKey, Guid.Empty, ct) ?? new();

    public Task SavePolicyAsync(SchedulingPolicy policy, CancellationToken ct) =>
        store.SaveAsync(PolicyKey, Guid.Empty, policy, ct);

    public async Task<WorkoutScheduleView?> ReadAsync(Guid user, Guid id, CancellationToken ct)
    {
        if (await store.ReadPlanAsync(user, id, ct) is not { } plan) return null;
        var policy = await PolicyAsync(ct);
        var schedule = await store.ReadAsync<Schedule>(ScheduleKey, id, ct);
        var today = Today(schedule?.TimeZoneId);
        var suggested = Suggest(plan.Start.DayOfWeek, plan.Days.Count);
        if (!policy.Enabled || schedule is null || plan.Days.Count != schedule.Days.Length)
            return new(policy, [], suggested, [], today, plan.End);

        var firstWeek = Math.Max(0, (today.DayNumber - plan.Start.DayNumber) / 7 - 1);
        var from = DateOnly.FromDayNumber(Math.Min(plan.End.DayNumber, plan.Start.DayNumber + firstWeek * 7));
        var to = DateOnly.FromDayNumber(Math.Min(plan.End.DayNumber, Math.Max(from.DayNumber, today.DayNumber) + 14));
        var logs = await store.ReadScheduleLogsAsync(id, from, to, ct);
        return new(policy, schedule.Days, suggested, Occurrences(plan, schedule, from, to, today, logs), today, plan.End);
    }

    public async Task<string?> SetupAsync(Guid user, Guid id, WorkoutScheduleSetup request, CancellationToken ct)
    {
        var policy = await PolicyAsync(ct);
        if (!policy.Enabled || (request.Suggested ? !policy.AllowSuggested : !policy.AllowManual))
            return "This scheduling option is unavailable.";
        if (await store.ReadPlanAsync(user, id, ct) is not { } plan) return "Workout plan not found.";
        var days = request.Suggested ? Suggest(plan.Start.DayOfWeek, plan.Days.Count) : request.TrainingDays ?? [];
        if (days.Length is < 1 or > 7 || days.Length != plan.Days.Count || days.Distinct().Count() != days.Length ||
            days.Any(day => !Enum.IsDefined(day))) return $"Choose {plan.Days.Count} different training weekdays.";
        if (!TryZone(request.TimeZoneId, out var zone)) return "Choose a valid time zone.";
        if (await store.ReadAsync<Schedule>(ScheduleKey, id, ct) is not null)
            return "This plan already has a schedule. Move individual workouts to change their dates.";
        await store.SaveAsync(ScheduleKey, id, new Schedule(days, zone.Id, []), ct);
        return null;
    }

    public async Task<string?> MoveAsync(Guid user, Guid id, MoveWorkoutDay request, CancellationToken ct)
    {
        if (!(await PolicyAsync(ct)).Enabled) return "Workout scheduling is disabled.";
        if (await store.ReadPlanAsync(user, id, ct) is not { } plan) return "Workout plan not found.";
        if (await store.ReadAsync<Schedule>(ScheduleKey, id, ct) is not { } schedule ||
            schedule.Days.Length != plan.Days.Count) return "Set up a schedule first.";

        var today = Today(schedule.TimeZoneId);
        if (request.OriginalDate < plan.Start || request.OriginalDate > plan.End ||
            request.NewDate < today || request.NewDate < plan.Start || request.NewDate > plan.End)
            return "Choose today or a future date within the plan.";
        var prior = schedule.Moves.FirstOrDefault(move => move.DayId == request.DayId && move.OriginalDate == request.OriginalDate);
        var effective = prior?.NewDate ?? request.OriginalDate;
        var from = new[] { effective, request.OriginalDate, request.NewDate }.Min();
        var to = new[] { effective, request.OriginalDate, request.NewDate }.Max();
        var logs = await store.ReadScheduleLogsAsync(id, from, to, ct);
        var items = Occurrences(plan, schedule, from, to, today, logs);
        var workout = items.FirstOrDefault(item => item.DayId == request.DayId && item.OriginalDate == request.OriginalDate);
        if (workout is null || workout.Status == "Completed") return "Only unfinished scheduled workouts can be moved.";
        if (items.Any(item => item != workout && item.Date == request.NewDate) || logs.Any(log => log.Date == request.NewDate))
            return "There is already a workout on that date.";
        var moves = schedule.Moves.Where(move => move != prior).ToList();
        if (request.NewDate != request.OriginalDate) moves.Add(request);
        await store.SaveAsync(ScheduleKey, id, schedule with { Moves = moves }, ct);
        return null;
    }

    private IReadOnlyList<ScheduledWorkout> Occurrences(SchedulePlan plan, Schedule schedule,
        DateOnly from, DateOnly to, DateOnly today, IReadOnlyList<ScheduleLog> logs)
    {
        var weekdays = schedule.Days.OrderBy(day => Offset(plan.Start.DayOfWeek, day)).ToArray();
        var moved = schedule.Moves.ToDictionary(move => (move.DayId, move.OriginalDate), move => move.NewDate);
        var completed = logs.Select(log => (log.DayId, log.Date)).ToHashSet();
        var results = new List<ScheduledWorkout>();
        for (var week = plan.Start.DayNumber; week <= plan.End.DayNumber; week += 7)
        {
            for (var i = 0; i < weekdays.Length; i++)
            {
                var number = week + Offset(plan.Start.DayOfWeek, weekdays[i]);
                if (number > plan.End.DayNumber) break;
                var original = DateOnly.FromDayNumber(number);
                var day = plan.Days[i];
                var date = moved.GetValueOrDefault((day.Id, original), original);
                if (date < from || date > to) continue;
                var status = completed.Contains((day.Id, date)) || completed.Contains((day.Id, original))
                    ? "Completed" : date < today ? "Missed" : "Scheduled";
                results.Add(new(day.Id, day.Name, original, date, status));
            }
        }
        return results.OrderBy(item => item.Date).ToList();
    }

    private DateOnly Today(string? zoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TryZone(zoneId, out var zone) ? zone : TimeZoneInfo.Utc).DateTime);

    private static bool TryZone(string? zoneId, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        return string.IsNullOrWhiteSpace(zoneId) ||
            (zoneId.Length <= 128 && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out zone!));
    }

    private static DayOfWeek[] Suggest(DayOfWeek start, int count) => count is >= 1 and <= 7
        ? Enumerable.Range(0, count).Select(i => (DayOfWeek)(((int)start + i * 7 / count) % 7)).ToArray()
        : [];

    private static int Offset(DayOfWeek start, DayOfWeek day) => ((int)day - (int)start + 7) % 7;

    private sealed record Schedule(DayOfWeek[] Days, string TimeZoneId, List<MoveWorkoutDay> Moves);
}
