using AndroidPlatform = Microsoft.Maui.Controls.PlatformConfiguration.Android;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace FitnessPlatform.Mobile;

internal sealed class MemberTabsPage : Microsoft.Maui.Controls.TabbedPage
{
    public MemberTabsPage(MemberTrainingApi api)
    {
        On<AndroidPlatform>().SetToolbarPlacement(ToolbarPlacement.Bottom);
        AddTab("Plans", new WorkoutPlansPage(api));
        AddTab("Exercises", new ExerciseLibraryPage(api));
        AddTab("History", new WorkoutHistoryPage(api));
        AddTab("Analytics", new WorkoutAnalyticsPage(api));
        AddTab("Profile", new MemberProfilePage(api));
    }

    private void AddTab(string title, ContentPage page) =>
        Children.Add(new Microsoft.Maui.Controls.NavigationPage(page) { Title = title });
}
