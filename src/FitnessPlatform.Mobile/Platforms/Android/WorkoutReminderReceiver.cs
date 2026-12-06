using Android.App;
using Android.Content;
using Android.OS;

namespace FitnessPlatform.Mobile;

[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionTimezoneChanged, Intent.ActionTimeChanged, Intent.ActionMyPackageReplaced])]
public sealed class WorkoutReminderReceiver : BroadcastReceiver
{
    private const string ReminderAction = "com.reppath.beta.WORKOUT_REMINDER";
    private const string ChannelId = "reppath_workout_reminders";
    private const int ReminderId = 5213;
    internal const string EnabledKey = "workout-reminder-enabled";
    internal const string TimeKey = "workout-reminder-minute";
    internal const string QuietStartKey = "workout-reminder-quiet-start";
    internal const string QuietEndKey = "workout-reminder-quiet-end";
    private const string LastDayKey = "workout-reminder-last-day";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null || !Preferences.Default.Get(EnabledKey, false))
            return;

        if (intent.Action == ReminderAction)
        {
            var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, DeviceTimeZone()).DateTime;
            var day = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var minute = now.Hour * 60 + now.Minute;
            var time = Preferences.Default.Get(TimeKey, 18 * 60);
            if (intent.GetStringExtra("day") == day && minute >= time && !InQuietHours(minute) &&
                Preferences.Default.Get(LastDayKey, "") != day)
            {
                Publish(context);
                Preferences.Default.Set(LastDayKey, day);
            }
        }

        var zoneId = intent.Action == Intent.ActionTimezoneChanged ? intent.GetStringExtra("time-zone") : null;
        Schedule(context, zoneId);
    }

    internal static void Schedule(Context context, string? zoneId = null)
    {
        var manager = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
        using var intent = new Intent(context, typeof(WorkoutReminderReceiver)).SetAction(ReminderAction)!;
        if (!Preferences.Default.Get(EnabledKey, false))
        {
            using var previous = PendingIntent.GetBroadcast(context, ReminderId, intent,
                PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
            if (previous is not null) manager.Cancel(previous);
            return;
        }

        var minute = Preferences.Default.Get(TimeKey, 18 * 60);
        if (InQuietHours(minute))
        {
            using var previous = PendingIntent.GetBroadcast(context, ReminderId, intent,
                PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
            if (previous is not null) manager.Cancel(previous);
            return;
        }

        var zone = DeviceTimeZone(zoneId);
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime;
        var next = now.Date.AddMinutes(minute);
        if (next <= now) next = next.AddDays(1);
        while (zone.IsInvalidTime(next)) next = next.AddMinutes(1);
        var utc = TimeZoneInfo.ConvertTimeToUtc(next, zone);
        intent.PutExtra("day", next.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        using var pending = PendingIntent.GetBroadcast(context, ReminderId, intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        if (pending is not null)
            manager.Set(AlarmType.RtcWakeup, new DateTimeOffset(utc).ToUnixTimeMilliseconds(), pending);
    }

    private static TimeZoneInfo DeviceTimeZone(string? zoneId = null)
    {
        var id = zoneId ?? Java.Util.TimeZone.Default?.ID;
        return id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : TimeZoneInfo.Local;
    }

    internal static bool InQuietHours(int minute)
    {
        var start = Preferences.Default.Get(QuietStartKey, 22 * 60);
        var end = Preferences.Default.Get(QuietEndKey, 7 * 60);
        return start < end ? minute >= start && minute < end : start > end && (minute >= start || minute < end);
    }

    internal static void Disable()
    {
        Preferences.Default.Remove(EnabledKey);
        Preferences.Default.Remove(TimeKey);
        Preferences.Default.Remove(QuietStartKey);
        Preferences.Default.Remove(QuietEndKey);
        Preferences.Default.Remove(LastDayKey);
        var context = Android.App.Application.Context;
        Schedule(context);
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).Cancel(ReminderId);
    }

    private static void Publish(Context context)
    {
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        if (!manager.AreNotificationsEnabled()) return;
        using var channel = new NotificationChannel(ChannelId, "Workout reminders", NotificationImportance.Default);
        manager.CreateNotificationChannel(channel);
        using var open = new Intent(context, typeof(MainActivity));
        using var activity = PendingIntent.GetActivity(context, ReminderId, open, PendingIntentFlags.Immutable);
        using var builder = new Notification.Builder(context, ChannelId)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetContentTitle("Time for your workout")
            .SetContentText("Open RepPath to review or log your training.")
            .SetAutoCancel(true)
            .SetContentIntent(activity);
        using var notification = builder.Build();
        manager.Notify(ReminderId, notification);
    }
}
