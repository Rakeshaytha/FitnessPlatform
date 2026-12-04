using FitnessPlatform.Contracts.WorkoutSessions;
using Plugin.Maui.Health;
using Plugin.Maui.Health.Enums;

namespace FitnessPlatform.Mobile;

internal sealed class ConnectedWorkoutsPage : MemberContentPage
{
    internal static string HealthPlatform => OperatingSystem.IsIOS() ? "Apple Health" : "Health Connect";
    internal static bool HealthPlatformSupported => OperatingSystem.IsIOS() || OperatingSystem.IsAndroidVersionAtLeast(28);

    private readonly Label result = new();
    private readonly Label autoStatus = new();
    private readonly MemberTrainingApi api;

    internal ConnectedWorkoutsPage(MemberTrainingApi api) : base("Connected workouts")
    {
        this.api = api;
        Body.Add(Text($"RepPath imports supported cardio workouts from {HealthPlatform}. Connect your watch to your phone's health app first."));
        Body.Add(TextAction($"Enable automatic {HealthPlatform} import", () => ChangeAutomaticAsync(true)));
        Body.Add(TextAction("Turn automatic import off", () => ChangeAutomaticAsync(false)));
        Body.Add(autoStatus);
        Body.Add(TextAction($"Enable automatic export to {HealthPlatform}", () => ChangeExportAsync(true)));
        Body.Add(TextAction("Turn automatic export off", () => ChangeExportAsync(false)));
        Body.Add(TextAction("Import now", () => RunAsync(async () =>
        {
            if (!await RequestReadAsync()) return;
            await ImportAsync();
        }, $"Could not import workouts from {HealthPlatform}.")));
        Body.Add(TextAction("Connect WHOOP", () => RunAsync(async () =>
        {
            var start = await api.PostAsync<WhoopImportStart>(
                $"{MemberTrainingApi.SessionsPath}/whoop/mobile/start", new { });
            if (!Uri.TryCreate(start.Url, UriKind.Absolute, out var address) || address.Scheme != "https" ||
                address.Host != "api.prod.whoop.com")
                throw new HttpRequestException("Invalid WHOOP authorization address.");
            var callback = await WebAuthenticator.Default.AuthenticateAsync(address, new Uri("reppath-auth://google"));
            if (!callback.Properties.TryGetValue("whoopState", out var state) || state != start.State ||
                !callback.Properties.TryGetValue("whoopCode", out var code) || string.IsNullOrWhiteSpace(code))
            {
                result.Text = "WHOOP authorization was cancelled or expired.";
                return;
            }

            var imported = await api.PostAsync<WhoopMobileImportResult>(
                $"{MemberTrainingApi.SessionsPath}/whoop/mobile/import", new WhoopImportComplete(code, state));
            await api.HealthWorkoutSync.SaveWhoopConnectionAsync(imported.Connection);
            result.Text = imported.Message ?? (imported.Workouts is { } workouts
                ? $"WHOOP connected. {Describe(workouts)}" : "WHOOP workout sync has not completed.");
        }, "Could not import WHOOP workouts.")));
        Body.Add(TextAction("Disconnect WHOOP", () => RunAsync(async () =>
        {
            await api.HealthWorkoutSync.SaveWhoopConnectionAsync(null);
            result.Text = "WHOOP disconnected on this device.";
        }, "Could not disconnect WHOOP.")));
        Body.Add(result);
        Body.Add(Text($"To share a completed RepPath workout, choose Export to {HealthPlatform} in Workout History."));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RunAsync(async () =>
        {
            var enabled = await api.HealthWorkoutSync.IsEnabledAsync();
            autoStatus.Text = enabled ? "Automatic import is on." : "Automatic import is off.";
        }, "Could not check automatic import.");
    }

    private Task ChangeAutomaticAsync(bool enable) => RunAsync(async () =>
    {
        if (enable && !await RequestReadAsync()) return;
        await api.HealthWorkoutSync.SetEnabledAsync(enable);
        autoStatus.Text = enable ? "Automatic import is on. RepPath checks for workouts when the app opens." : "Automatic import is off.";
        if (enable) await ImportAsync();
    }, "Could not update automatic import.");

    private Task ChangeExportAsync(bool enable) => RunAsync(async () =>
    {
        if (enable && (!HealthPlatformSupported || !await HealthDataProvider.Default.RequestWorkoutPermissionAsync(PermissionType.Write)))
        {
            result.Text = "Workout write permission was not granted.";
            return;
        }

        await api.HealthWorkoutSync.SetAutomaticExportAsync(enable);
        result.Text = enable ? $"New RepPath workouts will be shared with {HealthPlatform} when you finish them."
            : "Automatic export is off.";
    }, "Could not change automatic export.");

    private async Task<bool> RequestReadAsync()
    {
        if (!HealthPlatformSupported)
        {
            result.Text = "Health Connect requires Android 9 or later.";
            return false;
        }
        if (await HealthDataProvider.Default.RequestWorkoutPermissionAsync(PermissionType.Read)) return true;
        result.Text = "Workout read permission was not granted.";
        return false;
    }

    private async Task ImportAsync() => result.Text = Describe(await api.HealthWorkoutSync.ImportAsync());

    private static string Describe(HealthWorkoutImportResult summary) =>
        summary.Imported == 0 && summary.AlreadyRecorded == 0 ? "No supported workouts found."
        : $"Imported {summary.Imported} workouts. {summary.AlreadyRecorded} already recorded.";
}
