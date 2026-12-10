using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Application.WorkoutSessions;

public static class WorkoutReminderScheduleEvaluator
{
    public static string? Validate(WorkoutReminderSchedule? schedule)
    {
        if (schedule is null)
            return "Reminder schedule is required.";

        if (schedule.LocalMinuteOfDay is < 0 or >= 24 * 60)
            return "Choose a valid reminder time of day.";

        if (schedule.QuietHoursStartMinute is < 0 or >= 24 * 60 ||
            schedule.QuietHoursEndMinute is < 0 or >= 24 * 60)
            return "Choose valid quiet hours.";

        if (string.IsNullOrWhiteSpace(schedule.TimeZoneId) || schedule.TimeZoneId.Length > 100 ||
            !TryResolveTimeZone(schedule.TimeZoneId, out _))
            return "Choose a valid IANA or system time zone.";

        if (schedule.Enabled)
        {
            if (schedule.Weekdays is null || schedule.Weekdays.Count == 0)
                return "Select at least one weekday for workout reminders.";

            if (IsInQuietHours(schedule.LocalMinuteOfDay, schedule.QuietHoursStartMinute, schedule.QuietHoursEndMinute))
                return "The reminder time falls within your quiet hours.";
        }

        return null;
    }

    public static bool IsInQuietHours(int minuteOfDay, int quietStartMinute, int quietEndMinute)
    {
        if (quietStartMinute == quietEndMinute)
            return false;

        return quietStartMinute < quietEndMinute
            ? minuteOfDay >= quietStartMinute && minuteOfDay < quietEndMinute
            : minuteOfDay >= quietStartMinute || minuteOfDay < quietEndMinute;
    }

    public static DateOnly GetLocalDate(DateTimeOffset utcNow, string timeZoneId)
    {
        var zone = TryResolveTimeZone(timeZoneId, out var resolved) ? resolved : TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
    }

    public static WorkoutReminderEvaluationResponse EvaluateInApp(
        WorkoutReminderSchedule schedule,
        DateTimeOffset utcNow,
        bool completedWorkoutToday,
        bool alreadyPromptedToday = false)
    {
        if (!schedule.Enabled || schedule.Weekdays is null || schedule.Weekdays.Count == 0)
            return new(false, "DISABLED", "Workout reminders are turned off.", null);

        var zone = TryResolveTimeZone(schedule.TimeZoneId, out var resolved) ? resolved : TimeZoneInfo.Utc;
        var localNow = TimeZoneInfo.ConvertTime(utcNow, zone);
        var currentMinute = localNow.Hour * 60 + localNow.Minute;
        var nextUtc = ComputeNextReminderUtc(schedule, zone, localNow, skipToday: completedWorkoutToday || alreadyPromptedToday || currentMinute >= schedule.LocalMinuteOfDay);

        if (completedWorkoutToday)
            return new(false, "SUPPRESSED_COMPLETED_TODAY", "Today's workout is already complete. Reminder suppressed.", nextUtc);

        if (alreadyPromptedToday)
            return new(false, "SUPPRESSED_DEDUPED", "Today's reminder was already delivered.", nextUtc);

        if (IsInQuietHours(currentMinute, schedule.QuietHoursStartMinute, schedule.QuietHoursEndMinute))
            return new(false, "SUPPRESSED_QUIET_HOURS", "Reminder suppressed during quiet hours.", nextUtc);

        if (schedule.Weekdays.Contains(localNow.DayOfWeek) && currentMinute >= schedule.LocalMinuteOfDay)
            return new(true, "DUE_NOW", "Time for your scheduled workout.", nextUtc);

        return new(false, "SCHEDULED_LATER", "Your next workout reminder is scheduled.", nextUtc);
    }

    private static DateTimeOffset? ComputeNextReminderUtc(
        WorkoutReminderSchedule schedule,
        TimeZoneInfo zone,
        DateTimeOffset localNow,
        bool skipToday)
    {
        var days = schedule.Weekdays!.Distinct().ToHashSet();
        var startOffset = skipToday ? 1 : 0;
        for (var offset = startOffset; offset <= 7; offset++)
        {
            var candidateDate = localNow.Date.AddDays(offset);
            if (!days.Contains(candidateDate.DayOfWeek)) continue;
            var candidateLocal = candidateDate.AddMinutes(schedule.LocalMinuteOfDay);
            if (zone.IsInvalidTime(candidateLocal))
                candidateLocal = candidateLocal.AddHours(1);
            var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(candidateLocal, DateTimeKind.Unspecified), zone);
            return new DateTimeOffset(utc, TimeSpan.Zero);
        }

        return null;
    }

    public static bool TryResolveTimeZone(string timeZoneId, out TimeZoneInfo timeZone)
    {
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
            return true;
        }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            timeZone = TimeZoneInfo.Utc;
            return false;
        }
    }
}
