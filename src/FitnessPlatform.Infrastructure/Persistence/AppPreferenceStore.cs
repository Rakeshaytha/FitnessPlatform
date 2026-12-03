using System.Text.Json;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class AppPreferenceStore(FitnessPlatformDbContext db) : IAppPreferenceStore
{
    public async Task<T?> ReadAsync<T>(string category, Guid ownerId, CancellationToken ct) where T : class
    {
        var value = await db.Set<AppPreference>().AsNoTracking().Where(row => row.Category == category && row.OwnerId == ownerId)
            .Select(row => row.Value).SingleOrDefaultAsync(ct);
        return value is null ? null : JsonSerializer.Deserialize<T>(value);
    }

    public async Task SaveAsync<T>(string category, Guid ownerId, T value, CancellationToken ct) where T : class
    {
        var row = await db.Set<AppPreference>().FindAsync([category, ownerId], ct);
        if (row is null)
        {
            row = new() { Category = category, OwnerId = ownerId };
            db.Add(row);
        }
        row.Value = JsonSerializer.Serialize(value);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SchedulePlan?> ReadPlanAsync(Guid userId, Guid assignmentId, CancellationToken ct)
    {
        var assignment = await db.MemberWorkoutPlanAssignments.AsNoTracking()
            .Where(item => item.Id == assignmentId && item.UserProfile.UserId == userId &&
                (item.Status == "Active" || item.Status == "Saved"))
            .Select(item => new { item.StartDate, item.EndDate, item.WorkoutPlanId, item.WorkoutPlan.DurationWeeks })
            .SingleOrDefaultAsync(ct);
        if (assignment is null || assignment.DurationWeeks < 1) return null;
        var end = DateOnly.FromDayNumber((int)Math.Min(assignment.EndDate?.DayNumber ?? DateOnly.MaxValue.DayNumber,
            assignment.StartDate.DayNumber + assignment.DurationWeeks * 7L - 1));
        var days = await db.WorkoutPlanDays.AsNoTracking()
            .Where(day => day.WorkoutPlanId == assignment.WorkoutPlanId && !day.IsRestDay && day.Exercises.Any())
            .OrderBy(day => day.DayNumber).Select(day => new ScheduleDay(day.Id, day.Name)).ToListAsync(ct);
        return new(assignment.StartDate, end, days);
    }

    public async Task<IReadOnlyList<ScheduleLog>> ReadScheduleLogsAsync(Guid assignmentId, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.WorkoutSessions.AsNoTracking().Where(session => session.MemberWorkoutPlanAssignmentId == assignmentId &&
            session.WorkoutPlanDayId.HasValue && session.Status == WorkoutSessionStatuses.Completed &&
            session.WorkoutDate >= from && session.WorkoutDate <= to)
            .Select(session => new ScheduleLog(session.WorkoutPlanDayId!.Value, session.WorkoutDate)).ToListAsync(ct);
}
