using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal static class AppLanguage
{
    private const string Key = "reppath.language";
    internal static MemberLanguage Current => MemberLanguage.Find(Preferences.Default.Get(Key, "en"));
    internal static event Action? Changed;
    internal static string Text(string label) => MemberUiText.Get(Current.Code, label);

    internal static void Select(MemberLanguage language)
    {
        if (language.Code == Current.Code) return;
        Preferences.Default.Set(Key, language.Code);
        Changed?.Invoke();
    }
}

internal sealed class MemberLanguagePage : MemberContentPage
{
    internal MemberLanguagePage() : base(AppLanguage.Current.PreviewLabel)
    {
        Body.Clear();
        FlowDirection = AppLanguage.Current.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Body.Add(Card(Heading(AppLanguage.Current.PreviewLabel),
            Text("Navigation, key settings, and some search and filter controls are translated. Exercise category names, workout logging, progress screens, and policy text may still appear in English.")));

        var choices = new AppSelectionField
        {
            Title = AppLanguage.Current.Language,
            ItemsSource = MemberLanguage.Options.Select(language => language.Indian ? $"{language.Name} · India" : language.Name).ToArray(),
            SelectedIndex = MemberLanguage.Options.ToList().IndexOf(AppLanguage.Current)
        };
        Body.Add(Card(choices, AppControls.Action("Apply language", async () =>
        {
            if (choices.SelectedIndex < 0) return;
            AppLanguage.Select(MemberLanguage.Options[choices.SelectedIndex]);
            await Navigation.PopAsync();
        })));
    }
}

internal sealed class MemberInformationPage : MemberContentPage
{
    internal MemberInformationPage(string title, IReadOnlyList<MemberInformation.Section> sections, string? note = null,
        View? action = null) : base(title)
    {
        if (note is not null) Body.Add(Text(note));
        foreach (var section in sections) Body.Add(Card(Heading(section.Heading), Text(section.Text)));
        if (action is not null) Body.Add(action);
    }
}
