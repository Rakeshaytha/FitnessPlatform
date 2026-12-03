using FitnessPlatform.Contracts.Profiles;
using AndroidPlatform = Microsoft.Maui.Controls.PlatformConfiguration.Android;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace FitnessPlatform.Mobile;

internal sealed class MemberTabsPage : Microsoft.Maui.Controls.TabbedPage
{
    private readonly List<ToolbarItem> profileButtons = [];
    private bool openingProfile;

    public MemberTabsPage(MemberTrainingApi api)
    {
        On<AndroidPlatform>().SetToolbarPlacement(ToolbarPlacement.Bottom);
        AddTab("Plans", new WorkoutPlansPage(api));
        AddTab("Exercises", new ExerciseLibraryPage(api));
        AddTab("History", new WorkoutHistoryPage(api));
        AddTab("Analytics", new WorkoutAnalyticsPage(api));
        foreach (var navigation in Children.OfType<NavigationPage>())
        {
            var avatar = new ToolbarItem { Text = "My profile", IconImageSource = ImageSource.FromFile("tab_avatar") };
            avatar.Clicked += async (_, _) =>
            {
                if (openingProfile || navigation.CurrentPage is MemberProfilePage) return;
                openingProfile = true;
                try { await navigation.PushAsync(new MemberProfilePage(api), animated: true); }
                finally { openingProfile = false; }
            };
            profileButtons.Add(avatar);
            var root = navigation.RootPage;
            root.ToolbarItems.Add(avatar);
            navigation.Popped += async (_, args) =>
            {
                if (args.Page is MemberProfilePage)
                    await RefreshAvatarsAsync(api);
            };
        }

        Loaded += async (_, _) => await RefreshAvatarsAsync(api);
#if ANDROID
        Loaded += (_, _) =>
        {
            if (Handler?.PlatformView is global::Android.Views.View view)
                view.Post(StyleAndroidTabs);
            else
                Dispatcher.Dispatch(StyleAndroidTabs);
        };
#endif
    }

    private async Task RefreshAvatarsAsync(MemberTrainingApi api)
    {
        try
        {
            var profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
            var photo = Uri.TryCreate(profile.ImageUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                ? uri : null;
            foreach (var button in profileButtons)
                button.IconImageSource = photo is null ? ImageSource.FromFile("tab_avatar") : ImageSource.FromUri(photo);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            // Keep the existing avatar if the profile cannot be refreshed.
        }
    }

    private void AddTab(string title, ContentPage page) =>
        Children.Add(new Microsoft.Maui.Controls.NavigationPage(page) { Title = title });

#if ANDROID
    private static readonly string[] TabDrawables = ["tab_plans", "tab_exercises", "tab_history", "tab_analytics"];

    private void StyleAndroidTabs()
    {
        var view = Handler?.PlatformView as global::Android.Views.View;
        var decor = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView;
        var tabBar = FindTabBar(view) ?? FindTabBar(decor);
        if (tabBar is null) return;

        var density = tabBar.Resources?.DisplayMetrics?.Density ?? 1f;
        tabBar.ItemIconSize = (int)Math.Round(26 * density);
        var height = (int)Math.Round(68 * density);
        tabBar.SetMinimumHeight(height);
        if (tabBar.LayoutParameters is { Height: >= 0 } layout && layout.Height < height)
        {
            layout.Height = height;
            tabBar.LayoutParameters = layout;
        }

        var states = new[] { new[] { global::Android.Resource.Attribute.StateChecked }, Array.Empty<int>() };
        tabBar.ItemIconTintList = new global::Android.Content.Res.ColorStateList(states,
            [unchecked((int)0xFFA4402A), unchecked((int)0xFF695B53)]);

        var menu = tabBar.Menu;
        var resources = tabBar.Resources;
        for (var index = 0; resources is not null && index < Math.Min(menu.Size(), TabDrawables.Length); index++)
        {
            var drawableId = resources.GetIdentifier(TabDrawables[index], "drawable", tabBar.Context?.PackageName);
            if (drawableId != 0)
                menu.GetItem(index)?.SetIcon(drawableId);
            if (tabBar.GetChildAt(0) is global::Android.Views.ViewGroup items && items.GetChildAt(index) is { } tab)
            {
                var border = new global::Android.Graphics.Drawables.GradientDrawable();
                border.SetColor(global::Android.Graphics.Color.Transparent);
                border.SetCornerRadius(12 * density);
                border.SetStroke(Math.Max(1, (int)density), global::Android.Graphics.Color.ParseColor("#E6D9CE"));
                var ripple = global::Android.Content.Res.ColorStateList.ValueOf(global::Android.Graphics.Color.ParseColor("#F4C9B7"));
                var inset = new global::Android.Graphics.Drawables.InsetDrawable(border, (int)Math.Round(3 * density));
                tab.Background = new global::Android.Graphics.Drawables.RippleDrawable(ripple, inset, null);
            }
        }
    }

    private static Google.Android.Material.BottomNavigation.BottomNavigationView? FindTabBar(global::Android.Views.View? view)
    {
        if (view is Google.Android.Material.BottomNavigation.BottomNavigationView tabBar)
            return tabBar;
        if (view is global::Android.Views.ViewGroup parent)
        {
            for (var i = 0; i < parent.ChildCount; i++)
                if (FindTabBar(parent.GetChildAt(i)) is { } candidate)
                    return candidate;
        }
        return null;
    }
#endif
}
