using System.Text.Json;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class MemberPrivacyPage : MemberContentPage
{
    private static string ExportPath => Path.Combine(FileSystem.CacheDirectory, "reppath-member-data.json");

    private const string PreferencesPath = "api/member/privacy/preferences";
    private readonly MemberTrainingApi api;
    private readonly Switch analyticsAllowed = new();
    private readonly Button savePreference;

    public MemberPrivacyPage(MemberTrainingApi api) : base("Privacy")
    {
        this.api = api;
        analyticsAllowed.IsEnabled = false;
        SemanticProperties.SetDescription(analyticsAllowed, "Allow optional product analytics");
        savePreference = TextAction("Save privacy preference", SavePrivacyPreferenceAsync);
        savePreference.IsEnabled = false;
        Body.Add(Card(Heading("How RepPath uses your data"), Text(MemberPrivacyNotice.AccountData)));
        Body.Add(Card(Heading("Optional product analytics"),
            Text(MemberPrivacyNotice.Analytics), analyticsAllowed, savePreference));
        Body.Add(Card(Heading("Export your data"),
            Text("Export your account details, profile, workout and dietary preferences, and workout logs as JSON. The file may contain sensitive information."),
            TextAction("Export my data", () => RunAsync(async () =>
            {
                using var data = await api.GetAsync<JsonDocument>("api/member/privacy/export");
                try
                {
                    await File.WriteAllTextAsync(ExportPath, data.RootElement.GetRawText());
                    await Share.Default.RequestAsync(new ShareFileRequest("RepPath member data",
                        new ShareFile(ExportPath, "application/json")));
                }
                catch (IOException)
                {
                    Results.Children.Clear();
                    Results.Add(Text("Your export could not be written. Check the available storage and try again."));
                }
            }, "Your export could not be generated. Try again."))));
        Body.Add(Card(Heading("AI consent"), new WorkoutAiConsentView(api)));
        Body.Add(Card(Heading("Account deletion"),
            Text(MemberPrivacyNotice.Deletion),
            TextAction("Request account deletion", () => RequestDeletionAsync(api))));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RunAsync(async () =>
        {
            var value = await api.GetAsync<MemberPrivacyPreferences>(PreferencesPath);
            analyticsAllowed.IsToggled = value.ProductAnalyticsAllowed;
            analyticsAllowed.IsEnabled = savePreference.IsEnabled = true;
        }, "Could not load your privacy preference.");
    }

    private Task SavePrivacyPreferenceAsync() => RunAsync(async () =>
    {
        var saved = await api.PutAsync<MemberPrivacyPreferences>(PreferencesPath,
            new UpdateMemberPrivacyPreferences(analyticsAllowed.IsToggled));
        analyticsAllowed.IsToggled = saved.ProductAnalyticsAllowed;
        Results.Children.Clear();
        Results.Add(Text("Privacy preference saved."));
    }, "Could not save your privacy preference.");

    private Task RequestDeletionAsync(MemberTrainingApi api) => RunAsync(async () =>
    {
        const string path = "api/member/privacy/deletion";
        var request = await api.PostAsync<AccountDeletionStatus>(path + "/request", new { });
        Results.Children.Clear();
        Results.Add(Text($"Request reference {request.Reference:D}"));
        await Clipboard.Default.SetTextAsync(request.Reference.ToString("D"));
        var confirmation = await DisplayPromptAsync("Confirm account deletion",
            "Your tracking reference was copied. Account access will end immediately. Type DELETE to confirm.",
            accept: "Confirm request", maxLength: 6);
        if (confirmation != "DELETE") return;

        var status = await api.PostAsync<AccountDeletionStatus>(path + "/confirm",
            new AccountDeletionConfirmation(request.Reference, confirmation));
        if (status.ConfirmedAtUtc is not null)
        {
            await api.ClearLocalOfflineDataAsync();
            await DisplayAlertAsync("Request confirmed", "Your account was disabled. Keep the copied reference to track data removal.", "OK");
            MainPage.ClearMemberSession();
            if (Window is { } window) window.Page = new MainPage();
        }
    }, "Could not update the request. Verify your email and sign in again before confirming.");

    internal static void ClearCachedExport()
    {
        try { File.Delete(ExportPath); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
