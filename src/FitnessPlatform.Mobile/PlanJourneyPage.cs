namespace FitnessPlatform.Mobile;

internal sealed class PlanJourneyPage : MemberContentPage
{
    public PlanJourneyPage(MemberTrainingApi api) : base("Create workout plan")
    {
        Body.Add(MemberNavigationTile.Create("＋", "Build a custom plan",
            async () => await Navigation.PushAsync(new CreateTrainingPlanPage(api, await api.ReadSettingsAsync()))));
        Body.Add(MemberNavigationTile.Create("▤", "Browse approved templates",
            () => Navigation.PushAsync(new ApprovedTemplatesPage(api))));
        Body.Add(MemberNavigationTile.Create("▶", "Resume unfinished workout",
            () => Navigation.PushAsync(new PlanWorkoutPage(api))));
    }
}
