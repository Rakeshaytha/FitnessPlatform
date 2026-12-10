namespace FitnessPlatform.Contracts.Profiles;

public sealed record WorkoutReminderSchedule(
    bool Enabled = false,
    int LocalMinuteOfDay = 18 * 60,
    IReadOnlyList<DayOfWeek>? Weekdays = null,
    int QuietHoursStartMinute = 22 * 60,
    int QuietHoursEndMinute = 7 * 60,
    string TimeZoneId = "UTC");

public sealed record WorkoutReminderEvaluationResponse(
    bool ShouldPromptInApp,
    string StatusCode,
    string Message,
    DateTimeOffset? NextReminderUtc);
