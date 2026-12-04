using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;
using Plugin.Maui.Health;
using Plugin.Maui.Health.Enums;

namespace FitnessPlatform.Mobile;

internal sealed class MobileHealthWorkoutSync(MemberTrainingApi api)
{
    private string? preference;
    private bool running;
    private DateTimeOffset lastAttempt;
    private static readonly Dictionary<string, string> Activities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Running"] = "Running", ["Walking"] = "Walking", ["Cycling"] = "Cycling", ["Biking"] = "Cycling",
        ["Elliptical"] = "Elliptical", ["Rowing"] = "Rowing", ["Swimming"] = "Swimming",
        ["IndoorCycling"] = "Cycling", ["BikingStationary"] = "Cycling", ["RowingMachine"] = "Rowing"
    };

    private async Task<string> PreferenceAsync()
    {
        if (preference is not null) return preference;
        var profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
        return preference = $"automatic-health-import-{profile.UserId:D}";
    }

    internal async Task<bool> IsEnabledAsync() => Preferences.Default.Get(await PreferenceAsync(), false);

    internal async Task SetEnabledAsync(bool value) => Preferences.Default.Set(await PreferenceAsync(), value);

    internal async Task CheckOnForegroundAsync()
    {
        if (DateTimeOffset.UtcNow - lastAttempt < TimeSpan.FromMinutes(5))
            return;

        lastAttempt = DateTimeOffset.UtcNow;
        try
        {
            await SyncWhoopAsync();
            if (ConnectedWorkoutsPage.HealthPlatformSupported && await IsEnabledAsync() &&
                (!OperatingSystem.IsAndroid() || await HealthDataProvider.Default.CheckWorkoutPermissionAsync(PermissionType.Read)))
                await ImportAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException or
            OperationCanceledException or Plugin.Maui.Health.Exceptions.HealthException)
        {
            // Sync can be retried after the next foreground event or from Connected workouts.
        }
    }

    internal async Task SaveWhoopConnectionAsync(string? value)
    {
        var key = "whoop-" + await PreferenceAsync();
        if (value is null) SecureStorage.Default.Remove(key);
        else await SecureStorage.Default.SetAsync(key, value);
    }

    private async Task SyncWhoopAsync()
    {
        try
        {
            var key = "whoop-" + await PreferenceAsync();
            var connection = await SecureStorage.Default.GetAsync(key);
            if (string.IsNullOrWhiteSpace(connection)) return;
            var result = await api.PostAsync<WhoopMobileImportResult>(
                $"{MemberTrainingApi.SessionsPath}/whoop/mobile/sync", new SyncWhoopWorkouts(connection));
            // A member may have disconnected while the network request was in flight.
            if (await SecureStorage.Default.GetAsync(key) == connection)
                await SaveWhoopConnectionAsync(result.Connection);
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException or
            OperationCanceledException or System.Security.Cryptography.CryptographicException)
        {
            // Keep the connection so a temporary failure can be retried later.
        }
    }

    internal async Task SetAutomaticExportAsync(bool enabled) =>
        Preferences.Default.Set("export-" + await PreferenceAsync(), enabled);

    internal async Task ExportAfterCompletionAsync(WorkoutSessionResponse session)
    {
        try
        {
            if (session.CanExportToHealth && ConnectedWorkoutsPage.HealthPlatformSupported &&
                Preferences.Default.Get("export-" + await PreferenceAsync(), false))
                await ExportAsync(session, requestPermission: false);
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException or
            OperationCanceledException or Plugin.Maui.Health.Exceptions.HealthException)
        {
            // The workout is already saved in RepPath and can be exported manually from History.
        }
    }

    internal async Task<string> ExportAsync(WorkoutSessionResponse session, bool requestPermission)
    {
        if (!ConnectedWorkoutsPage.HealthPlatformSupported)
            return "The phone's health store is unavailable.";
        if (!session.CanExportToHealth)
            return "Only completed workouts recorded in RepPath can be exported.";
        var key = OperatingSystem.IsIOS()
            ? $"apple-health-export-{session.Id:D}" : $"health-connect-export-{session.Id:D}";
        if (Preferences.Default.Get(key, false))
            return "This workout was already exported from this device.";

        session = await api.GetAsync<WorkoutSessionResponse>($"{MemberTrainingApi.SessionsPath}/{session.Id}/health-export");
        if (session.CompletedAtUtc is not DateTime completed)
            return "Complete the workout before exporting.";

        var health = HealthDataProvider.Default;
        if (requestPermission && !await health.RequestWorkoutPermissionAsync(PermissionType.Write) ||
            !requestPermission && OperatingSystem.IsAndroid() && !await health.CheckWorkoutPermissionAsync(PermissionType.Write))
            return "Workout write permission is required.";
        var end = new DateTimeOffset(DateTime.SpecifyKind(completed, DateTimeKind.Utc));
        var start = new DateTimeOffset(DateTime.SpecifyKind(session.StartedAtUtc, DateTimeKind.Utc));
        if (start >= end && session.TotalDurationSeconds is > 0)
            start = end.AddSeconds(-session.TotalDurationSeconds.Value);
        if (start >= end) return "Add a workout duration before exporting.";

        await health.WriteWorkoutAsync(new Plugin.Maui.Health.Models.WorkoutSession
        {
            WorkoutType = ExportType(session.ExportActivity), From = start, Until = end,
            TotalDistanceInMeters = (double?)session.ExportDistanceMeters, Title = $"RepPath: {session.WorkoutDayName}"
        });
        Preferences.Default.Set(key, true);
        return $"Workout saved to {ConnectedWorkoutsPage.HealthPlatform}.";
    }

    private static WorkoutType ExportType(string? activity)
    {
        foreach (var (name, canonical) in Activities)
            if (canonical == activity && Enum.TryParse<WorkoutType>(name, out var type))
                return type;
        return WorkoutType.Other;
    }

    internal async Task<HealthWorkoutImportResult> ImportAsync()
    {
        if (running) return new HealthWorkoutImportResult(0, 0);
        running = true;
        try
        {
            var now = DateTimeOffset.Now;
            var records = await HealthDataProvider.Default.ReadWorkoutsAsync(WorkoutType.Other, now.AddDays(-7), now);
            var batch = records
                .Where(item => item.Title?.StartsWith("RepPath: ", StringComparison.Ordinal) != true &&
                    Activities.ContainsKey(item.WorkoutType.ToString()) &&
                    (item.Until - item.From).TotalSeconds is >= 1 and <= 86400)
                .Select(item => new ImportHealthWorkout(Activities[item.WorkoutType.ToString()],
                    item.From.ToLocalTime(), item.Until.ToLocalTime(),
                    DistanceMeters: item.TotalDistanceInMeters is >= 0 and <= 500000 ? (decimal?)item.TotalDistanceInMeters : null))
                .Distinct();
            var provider = OperatingSystem.IsIOS() ? "apple-health" : "health-connect";
            var imported = 0;
            var duplicates = 0;
            foreach (var chunk in batch.Chunk(100))
            {
                var output = await api.PostAsync<HealthWorkoutImportResult>(
                    $"{MemberTrainingApi.SessionsPath}/{provider}/import", new ImportHealthWorkoutsRequest(chunk));
                imported += output.Imported;
                duplicates += output.AlreadyRecorded;
            }
            return new HealthWorkoutImportResult(imported, duplicates);
        }
        finally { running = false; }
    }
}
