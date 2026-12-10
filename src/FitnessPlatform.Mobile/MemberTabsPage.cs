using FitnessPlatform.Contracts.Profiles;
using AndroidPlatform = Microsoft.Maui.Controls.PlatformConfiguration.Android;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace FitnessPlatform.Mobile;

internal sealed class MemberTabsPage : Microsoft.Maui.Controls.TabbedPage
{
    private readonly List<ToolbarItem> profileButtons = [];
    private readonly Label membership = new() { FontSize = 12, FontAttributes = FontAttributes.Bold };
    private readonly Border membershipBadge = new()
    {
        Padding = new Thickness(9, 4),
        VerticalOptions = LayoutOptions.Center,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
    };
    private bool openingProfile;

    public MemberTabsPage(MemberTrainingApi api)
    {
        On<AndroidPlatform>().SetToolbarPlacement(ToolbarPlacement.Bottom);
        On<AndroidPlatform>().SetIsSwipePagingEnabled(false);
        var plans = new WorkoutPlansPage(api);
        var title = MemberContentPage.Heading("Workout plans", 18);
        title.VerticalOptions = LayoutOptions.Center;
        membershipBadge.Content = membership;
        ShowMembership(api.HasActivePlusMembership);
        Microsoft.Maui.Controls.NavigationPage.SetTitleView(plans,
            new HorizontalStackLayout { Spacing = 8, Children = { title, membershipBadge } });
        AddTab("Exercises", new ExerciseLibraryPage(api));
        AddTab("Plans", plans);
        AddTab("History", new WorkoutHistoryPage(api));
        AddTab("Milestones", new WorkoutAnalyticsPage(api));
        AddTab("Settings", new MemberAppSettingsPage(api), "tab_settings.png");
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

        void ApplyLanguage()
        {
            var language = AppLanguage.Current;
            var titles = new[] { language.Exercises, language.Plans, language.History, language.Milestones, language.Settings };
            for (var i = 0; i < titles.Length; i++) Children[i].Title = titles[i];
            Page Root(int index) => ((NavigationPage)Children[index]).RootPage;
            if (language.Code == "en")
            {
                title.Text = "Workout plans";
                Root(0).Title = "Exercise library";
                Root(2).Title = "Workout History";
                Root(3).Title = "Personal Milestones";
            }
            else
            {
                title.Text = language.Plans;
                Root(0).Title = language.Exercises;
                Root(2).Title = language.History;
                Root(3).Title = language.Milestones;
            }
            Root(4).Title = language.Settings;
        }

        ApplyLanguage();
        Window? activeWindow = null;
#if ANDROID
        CancellationTokenSource? offlinePlanRetry = null;
#endif
        async Task SyncForegroundAsync()
        {
            await api.SyncPendingWorkoutAsync(includeQuarantined: false);
            await api.HealthWorkoutSync.CheckOnForegroundAsync();
        }
        async void SyncOnActivated(object? sender, EventArgs args) => await SyncForegroundAsync();
        async void SyncOnReconnect(object? sender, ConnectivityChangedEventArgs args)
        {
            if (args.NetworkAccess == NetworkAccess.Internet && activeWindow is not null)
                await api.SyncPendingWorkoutAsync(includeQuarantined: false);
        }

        Loaded += async (_, _) =>
        {
            AppLanguage.Changed -= ApplyLanguage;
            if (activeWindow is not null) activeWindow.Activated -= SyncOnActivated;
            AppLanguage.Changed += ApplyLanguage;
            activeWindow = Window;
            if (activeWindow is not null) activeWindow.Activated += SyncOnActivated;
            Connectivity.Current.ConnectivityChanged -= SyncOnReconnect;
            Connectivity.Current.ConnectivityChanged += SyncOnReconnect;
#if ANDROID
            offlinePlanRetry?.Cancel();
            offlinePlanRetry?.Dispose();
            offlinePlanRetry = new CancellationTokenSource();
            _ = RetryOfflineWorkoutsAsync(api, offlinePlanRetry.Token);
#endif
            await Task.WhenAll(RefreshAvatarsAsync(api), SyncForegroundAsync());
        };
        Unloaded += (_, _) =>
        {
            AppLanguage.Changed -= ApplyLanguage;
            if (activeWindow is not null) activeWindow.Activated -= SyncOnActivated;
            activeWindow = null;
            Connectivity.Current.ConnectivityChanged -= SyncOnReconnect;
#if ANDROID
            offlinePlanRetry?.Cancel();
            offlinePlanRetry?.Dispose();
            offlinePlanRetry = null;
#endif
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

#if ANDROID
    private static async Task RetryOfflineWorkoutsAsync(MemberTrainingApi api, CancellationToken cancellationToken)
    {
        // Android may report limited access or signal a connection before the API is reachable.
        // Retry all non-quarantined offline workout queues with capped exponential backoff while loaded.
        var consecutiveFailures = 0;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(FitnessPlatform.Contracts.WorkoutSessions.OfflineSyncPolicy.RetryDelay(consecutiveFailures), cancellationToken);
                if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
                {
                    consecutiveFailures = 0;
                    continue;
                }
                var hadTransientFailure = await api.SyncPendingWorkoutAsync(includeQuarantined: false, cancellationToken);
                consecutiveFailures = hadTransientFailure ? Math.Min(consecutiveFailures + 1, 4) : 0;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
#endif

    private async Task RefreshAvatarsAsync(MemberTrainingApi api)
    {
        try
        {
            var profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
            api.HasActivePlusMembership = profile.HasActivePlusMembership;
#if ANDROID
            if (!profile.HasActivePlusMembership)
                WorkoutReminderReceiver.Disable();
#endif
            ShowMembership(api.HasActivePlusMembership);
            var photo = MemberPhotoPicker.PhotoSource(profile.ImageUrl);
            foreach (var button in profileButtons)
                button.IconImageSource = photo ?? ImageSource.FromFile("tab_avatar");
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            // Keep the existing avatar if the profile cannot be refreshed.
        }
    }

    private void ShowMembership(bool plus)
    {
        membership.Text = plus ? "Plus" : "Free";
        membership.TextColor = plus ? KineticLogPage.Lime : KineticLogPage.Ink;
        membershipBadge.BackgroundColor = Color.FromArgb(plus ? "#273720" : "#242D3A");
        membershipBadge.Stroke = new SolidColorBrush(Color.FromArgb(plus ? "#607E32" : "#465367"));
        SemanticProperties.SetDescription(membership, plus ? "RepPath Plus membership" : "Free membership");
    }

    private void AddTab(string title, ContentPage page, string? icon = null) =>
        Children.Add(new Microsoft.Maui.Controls.NavigationPage(page) { Title = title, IconImageSource = icon is null ? null : ImageSource.FromFile(icon) });

#if ANDROID
    private static readonly string[] TabDrawables = ["tab_exercises", "tab_plans", "tab_history", "tab_milestones", "tab_settings"];

    private void StyleAndroidTabs()
    {
        var view = Handler?.PlatformView as global::Android.Views.View;
        var decor = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView;
        var tabBar = FindTabBar(view) ?? FindTabBar(decor);
        if (tabBar is null) return;

        var density = tabBar.Resources?.DisplayMetrics?.Density ?? 1f;
        tabBar.ItemIconSize = (int)Math.Round(23 * density);
        tabBar.SetBackgroundColor(global::Android.Graphics.Color.ParseColor("#151921"));
        var height = (int)Math.Round(66 * density);
        tabBar.SetMinimumHeight(height);
        if (tabBar.LayoutParameters is { Height: >= 0 } layout && layout.Height < height)
        {
            layout.Height = height;
            tabBar.LayoutParameters = layout;
        }

        var states = new[] { new[] { global::Android.Resource.Attribute.StateChecked }, Array.Empty<int>() };
        var tint = new global::Android.Content.Res.ColorStateList(states,
            [unchecked((int)0xFFC6F432), unchecked((int)0xFF94A3B8)]);
        tabBar.ItemIconTintList = tint;
        tabBar.ItemTextColor = tint;

        var menu = tabBar.Menu;
        var resources = tabBar.Resources;
        for (var index = 0; resources is not null && index < Math.Min(menu.Size(), TabDrawables.Length); index++)
        {
            var drawableId = resources.GetIdentifier(TabDrawables[index], "drawable", tabBar.Context?.PackageName);
            if (drawableId != 0)
                menu.GetItem(index)?.SetIcon(drawableId);
            if (tabBar.GetChildAt(0) is global::Android.Views.ViewGroup items && items.GetChildAt(index) is { } tab)
            {
                var selected = new global::Android.Graphics.Drawables.GradientDrawable();
                selected.SetColor(global::Android.Graphics.Color.ParseColor("#293621"));
                selected.SetCornerRadius(18 * density);
                var background = new global::Android.Graphics.Drawables.StateListDrawable();
                background.AddState([global::Android.Resource.Attribute.StateSelected], selected);
                background.AddState([], new global::Android.Graphics.Drawables.ColorDrawable(global::Android.Graphics.Color.Transparent));
                var inset = new global::Android.Graphics.Drawables.InsetDrawable(background, (int)Math.Round(4 * density));
                var ripple = global::Android.Content.Res.ColorStateList.ValueOf(global::Android.Graphics.Color.ParseColor("#354322"));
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
