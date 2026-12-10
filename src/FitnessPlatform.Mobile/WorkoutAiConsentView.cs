using System.Text.Json;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutAiConsentView : VerticalStackLayout
{
    private readonly MemberTrainingApi api;
    private readonly Guid? sessionId;
    private readonly VerticalStackLayout agreement = new() { Spacing = 8, IsVisible = false };
    private readonly Label message = MemberContentPage.Text("");
    private readonly Button open;
    private WorkoutAiConsent? consent;
    private bool busy;

    public WorkoutAiConsentView(MemberTrainingApi api, Guid? sessionId = null)
    {
        this.api = api;
        this.sessionId = sessionId;
        Spacing = 8;
        open = MemberContentPage.TextAction(sessionId.HasValue ? "Explain with AI" : "Manage AI consent", OpenAsync);
        Add(open);
        Add(agreement);
        Add(message);
    }

    private Task OpenAsync() => RunAsync(async () =>
    {
        consent = await api.GetAsync<WorkoutAiConsent>(WorkoutAiConsent.Path);
        if (sessionId is Guid id && consent.Agreed)
            await ExplainAsync(id);
        else
            ShowAgreement();
    });

    private void ShowAgreement()
    {
        if (consent is not { } current) return;
        agreement.Clear();
        agreement.Add(MemberContentPage.Heading("AI consent agreement"));
        agreement.Add(MemberContentPage.Text(current.AgreementText));
        agreement.Add(MemberContentPage.TextAction("Google Gemini terms", async () =>
            await Launcher.Default.OpenAsync(new Uri(current.TermsUrl))));
        if (current.Decision is not null)
            agreement.Add(MemberContentPage.Text(current.Agreed ? "Saved choice: Agreed" : "Saved choice: Rejected"));
        agreement.Add(WorkoutIcon.Header(
            MemberContentPage.TextAction(current.Agreed ? "Withdraw consent" : "Reject", () => DecideAsync("Reject")),
            MemberContentPage.TextAction("Agree", () => DecideAsync("Agree"))));
        agreement.IsVisible = true;
    }

    private Task DecideAsync(string decision) => RunAsync(async () =>
    {
        if (consent is null) return;
        consent = await api.PutAsync<WorkoutAiConsent>(WorkoutAiConsent.Path, new UpdateWorkoutAiConsent(consent.Version, decision));
        message.Text = consent.Agreed ? "AI consent saved." : "AI access is off.";
        if (sessionId is not Guid id)
        {
            ShowAgreement();
            return;
        }
        agreement.IsVisible = false;
        if (consent.Agreed) await ExplainAsync(id);
    });

    private async Task ExplainAsync(Guid id)
    {
        agreement.IsVisible = false;
        var result = await api.PostAsync<WorkoutAiExplanation>($"api/member/workout-sessions/{id:D}/recap/explain", new { });
        if (result.ConsentRequired)
        {
            consent = await api.GetAsync<WorkoutAiConsent>(WorkoutAiConsent.Path);
            ShowAgreement();
        }
        else
            message.Text = result.Text ?? "An AI explanation is unavailable. Your recap is still available.";
    }

    private async Task RunAsync(Func<Task> work)
    {
        if (busy) return;
        busy = true;
        open.IsEnabled = agreement.IsEnabled = false;
        message.Text = "";
        try { await work(); }
        catch (Exception error) when (error is HttpRequestException or JsonException or OperationCanceledException)
        {
            message.Text = "Could not complete the AI request. Please try again.";
        }
        finally
        {
            busy = false;
            open.IsEnabled = agreement.IsEnabled = true;
        }
    }
}
