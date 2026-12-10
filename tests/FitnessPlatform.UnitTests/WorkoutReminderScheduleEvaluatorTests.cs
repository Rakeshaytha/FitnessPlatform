using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.UnitTests;

public sealed class WorkoutReminderScheduleEvaluatorTests
{
    [Fact]
    public void RejectsReminderInsideQuietHoursAndInvalidTimeZone()
    {
        var inQuiet = new WorkoutReminderSchedule(
            Enabled: true,
            LocalMinuteOfDay: 23 * 60,
            Weekdays: [DayOfWeek.Monday],
            QuietHoursStartMinute: 22 * 60,
            QuietHoursEndMinute: 7 * 60,
            TimeZoneId: "UTC");
        Assert.NotNull(WorkoutReminderScheduleEvaluator.Validate(inQuiet));

        var badTz = inQuiet with { LocalMinuteOfDay = 18 * 60, TimeZoneId = "Not/A_Zone" };
        Assert.NotNull(WorkoutReminderScheduleEvaluator.Validate(badTz));

        var noDays = inQuiet with { LocalMinuteOfDay = 18 * 60, Weekdays = [] };
        Assert.NotNull(WorkoutReminderScheduleEvaluator.Validate(noDays));
    }

    [Fact]
    public void SuppressesReminderWhenWorkoutCompletedTodayOrDuringQuietHours()
    {
        // Thursday 2026-12-10 19:00 UTC
        var now = new DateTimeOffset(2026, 12, 10, 19, 0, 0, TimeSpan.Zero);
        var schedule = new WorkoutReminderSchedule(
            Enabled: true,
            LocalMinuteOfDay: 18 * 60,
            Weekdays: [DayOfWeek.Thursday, DayOfWeek.Saturday],
            QuietHoursStartMinute: 22 * 60,
            QuietHoursEndMinute: 7 * 60,
            TimeZoneId: "UTC");

        var due = WorkoutReminderScheduleEvaluator.EvaluateInApp(schedule, now, completedWorkoutToday: false);
        Assert.True(due.ShouldPromptInApp);
        Assert.Equal("DUE_NOW", due.StatusCode);

        var suppressedDone = WorkoutReminderScheduleEvaluator.EvaluateInApp(schedule, now, completedWorkoutToday: true);
        Assert.False(suppressedDone.ShouldPromptInApp);
        Assert.Equal("SUPPRESSED_COMPLETED_TODAY", suppressedDone.StatusCode);
        Assert.NotNull(suppressedDone.NextReminderUtc);
        Assert.Equal(DayOfWeek.Saturday, suppressedDone.NextReminderUtc!.Value.DayOfWeek);

        var quietNow = new DateTimeOffset(2026, 12, 10, 23, 0, 0, TimeSpan.Zero);
        var suppressedQuiet = WorkoutReminderScheduleEvaluator.EvaluateInApp(schedule, quietNow, completedWorkoutToday: false);
        Assert.False(suppressedQuiet.ShouldPromptInApp);
        Assert.Equal("SUPPRESSED_QUIET_HOURS", suppressedQuiet.StatusCode);
    }

    [Fact]
    public void RespectsTimeZoneWhenComputingNextReminder()
    {
        // 2026-12-10 14:30 UTC == 18:30 Asia/Dubai (UTC+4)
        var now = new DateTimeOffset(2026, 12, 10, 14, 30, 0, TimeSpan.Zero);
        var schedule = new WorkoutReminderSchedule(
            Enabled: true,
            LocalMinuteOfDay: 18 * 60,
            Weekdays: [DayOfWeek.Thursday],
            QuietHoursStartMinute: 22 * 60,
            QuietHoursEndMinute: 7 * 60,
            TimeZoneId: "Asia/Dubai");

        Assert.Null(WorkoutReminderScheduleEvaluator.Validate(schedule));
        var eval = WorkoutReminderScheduleEvaluator.EvaluateInApp(schedule, now, completedWorkoutToday: false);
        Assert.True(eval.ShouldPromptInApp);
        Assert.Equal("DUE_NOW", eval.StatusCode);
    }
}
