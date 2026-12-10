using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutReminderPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Switch enabled = new();
    private readonly TimePicker time = new();
    private readonly TimePicker quietStart = new();
    private readonly TimePicker quietEnd = new();

    internal WorkoutReminderPage(MemberTrainingApi api) : base("Workout reminders")
    {
        this.api = api;
        enabled.IsToggled = Preferences.Default.Get(WorkoutReminderReceiver.EnabledKey, false);
        time.Time = TimeSpan.FromMinutes(Preferences.Default.Get(WorkoutReminderReceiver.TimeKey, 18 * 60));
        quietStart.Time = TimeSpan.FromMinutes(Preferences.Default.Get(WorkoutReminderReceiver.QuietStartKey, 22 * 60));
        quietEnd.Time = TimeSpan.FromMinutes(Preferences.Default.Get(WorkoutReminderReceiver.QuietEndKey, 7 * 60));
        SemanticProperties.SetDescription(enabled, "Enable daily workout reminder");
        SemanticProperties.SetDescription(time, "Reminder time");
        SemanticProperties.SetDescription(quietStart, "Quiet hours start");
        SemanticProperties.SetDescription(quietEnd, "Quiet hours end");
        Body.Add(Card(Text("Enable a daily reminder on this device"), enabled,
            Text("Reminder time"), time, Text("Quiet hours start"), quietStart, Text("Quiet hours end"), quietEnd,
            Text("Equal quiet-hours times disable quiet hours.")));
        Body.Add(TextAction("Save reminder", () => RunAsync(SaveAsync, "Could not save the reminder. Try again.")));
        AddResults();
    }

    private async Task SaveAsync()
    {
        if (!enabled.IsToggled)
        {
            WorkoutReminderReceiver.Disable();
            await DisplayAlertAsync("Reminders disabled", "Workout reminders have been turned off on this device.", "OK");
            return;
        }

        var profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
        api.HasActivePlusMembership = profile.HasActivePlusMembership;
        if (!profile.HasActivePlusMembership)
        {
            WorkoutReminderReceiver.Disable();
            enabled.IsToggled = false;
            await DisplayAlertAsync("RepPath Plus required", "Workout reminders are available with RepPath Plus.", "OK");
            return;
        }

        var minute = Minutes(time);
        var start = Minutes(quietStart);
        var end = Minutes(quietEnd);
        var inQuietHours = start < end ? minute >= start && minute < end : start > end && (minute >= start || minute < end);
        if (inQuietHours)
        {
            await DisplayAlertAsync("Choose a different time", "The reminder time falls within your quiet hours.", "OK");
            return;
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            await Permissions.RequestAsync<ReminderPermission>() != PermissionStatus.Granted)
        {
            WorkoutReminderReceiver.Disable();
            enabled.IsToggled = false;
            await DisplayAlertAsync("Permission declined", "You can keep using RepPath and enable reminders later in Android settings.", "OK");
            return;
        }

        Preferences.Default.Set(WorkoutReminderReceiver.EnabledKey, true);
        Preferences.Default.Set(WorkoutReminderReceiver.TimeKey, minute);
        Preferences.Default.Set(WorkoutReminderReceiver.QuietStartKey, start);
        Preferences.Default.Set(WorkoutReminderReceiver.QuietEndKey, end);
        WorkoutReminderReceiver.Schedule(Android.App.Application.Context);
        await DisplayAlertAsync("Reminder saved", "RepPath will remind you around the selected local time.", "OK");
    }

    private static int Minutes(TimePicker picker) => (int)(picker.Time ?? TimeSpan.Zero).TotalMinutes;

    private sealed class ReminderPermission : Permissions.BasePlatformPermission
    {
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions => OperatingSystem.IsAndroidVersionAtLeast(33)
            ? [(Android.Manifest.Permission.PostNotifications, true)]
            : [];
    }
}
