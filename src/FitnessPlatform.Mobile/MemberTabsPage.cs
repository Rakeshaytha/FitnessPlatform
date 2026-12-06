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
        AddTab("Milestones", new WorkoutAnalyticsPage(api));
        foreach (var navigation in Children.OfType<NavigationPage>())
        {
            var avatar = new ToolbarItem { Text = "My profile", IconImageSource = ImageSource.FromFile("tab_avatar") };
            avatar.Clicked += async (_, _) =>
            {
                if (openingProfile || Navigation.ModalStack.Count > 0) return;
                openingProfile = true;
                try
                {
                    var profile = new MemberProfilePage(api, () => RefreshAvatarsAsync(api));
                    var modal = new NavigationPage(profile)
                    {
                        BarBackgroundColor = KineticLogPage.Canvas,
                        BarTextColor = KineticLogPage.Ink
                    };
                    await Navigation.PushModalAsync(modal, animated: true);
                }
                finally { openingProfile = false; }
            };
            profileButtons.Add(avatar);
            var root = navigation.RootPage;
            root.ToolbarItems.Add(avatar);
        }

        Window? activeWindow = null;
        async Task SyncForegroundAsync()
        {
            await api.SyncPendingWorkoutAsync();
            await api.HealthWorkoutSync.CheckOnForegroundAsync();
        }
        async void SyncOnActivated(object? sender, EventArgs args) => await SyncForegroundAsync();
        async void SyncOnReconnect(object? sender, ConnectivityChangedEventArgs args)
        {
            if (args.NetworkAccess == NetworkAccess.Internet && activeWindow is not null)
                await api.SyncPendingWorkoutAsync();
        }

        Loaded += async (_, _) =>
        {
            if (activeWindow is not null) activeWindow.Activated -= SyncOnActivated;
            activeWindow = Window;
            if (activeWindow is not null) activeWindow.Activated += SyncOnActivated;
            Connectivity.Current.ConnectivityChanged -= SyncOnReconnect;
            Connectivity.Current.ConnectivityChanged += SyncOnReconnect;
            await Task.WhenAll(RefreshAvatarsAsync(api), SyncForegroundAsync());
        };
        Unloaded += (_, _) =>
        {
            if (activeWindow is not null) activeWindow.Activated -= SyncOnActivated;
            activeWindow = null;
            Connectivity.Current.ConnectivityChanged -= SyncOnReconnect;
        };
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
            var photo = MemberPhotoPicker.PhotoSource(profile.ImageUrl);
            foreach (var button in profileButtons)
                button.IconImageSource = photo ?? ImageSource.FromFile("tab_avatar");
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            // Keep the existing avatar if the profile cannot be refreshed.
        }
    }

    private void AddTab(string title, ContentPage page) =>
        Children.Add(new Microsoft.Maui.Controls.NavigationPage(page) { Title = title });

#if ANDROID
    private static readonly string[] TabDrawables = ["tab_plans", "tab_exercises", "tab_history", "tab_milestones"];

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
            [unchecked((int)0xFFC6F432), unchecked((int)0xFF94A3B8)]);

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
                border.SetStroke(Math.Max(1, (int)density), global::Android.Graphics.Color.ParseColor("#303848"));
                var ripple = global::Android.Content.Res.ColorStateList.ValueOf(global::Android.Graphics.Color.ParseColor("#354322"));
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
