using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.Exercises;
using System.Reflection;

namespace FitnessPlatform.Mobile;

internal sealed class MemberAppSettingsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly AppSelectionField weight = new() { Title = "Weight unit", ItemsSource = new[] { "Kilograms (kg)", "Pounds (lb)" } };
    private readonly AppSelectionField distance = new() { Title = "Distance unit", ItemsSource = new[] { "Kilometres (km)", "Miles (mi)" } };
    private readonly AppSelectionField timer = new() { Title = "Timer display", ItemsSource = new[] { "Seconds", "Minutes and seconds" } };
    private readonly Switch automatic = new();
    private readonly Border timerVisibilityCard;
    private readonly Border restTimerCard;
    private readonly Border plusTimersCard;
    private readonly (WorkoutTimerLevels Level, string Label, Switch Choice)[] timerChoices =
    [
        (WorkoutTimerLevels.Workout, "Workout", new()),
        (WorkoutTimerLevels.Exercise, "Exercise", new()),
        (WorkoutTimerLevels.Set, "Set", new()),
        (WorkoutTimerLevels.Rep, "Rep", new()),
        (WorkoutTimerLevels.Rest, "Rest", new())
    ];
    private readonly Entry rest = new() { Keyboard = Keyboard.Text };
    private readonly List<Action> localize = [];
    private readonly Label restLabel = Text("Default rest");
    private const string Route = "api/member/settings";

    public MemberAppSettingsPage(MemberTrainingApi api) : base("Settings")
    {
        this.api = api;
        Body.Children.RemoveAt(0);
        Body.Add(Card(Heading("RepPath Plus"), RepPathPlusPage.OpenButton(Navigation)));
        Body.Add(Card(LocalizedHeading("Units & Display"),
            PickerField(weight), PickerField(distance), PickerField(timer)));
        var timerLevels = new VerticalStackLayout { Spacing = 2 };
        foreach (var (_, label, choice) in timerChoices)
        {
            choice.OnColor = KineticLogPage.Lime;
            SemanticProperties.SetDescription(choice, $"Show {label.ToLowerInvariant()} timer");
            if (timerLevels.Children.Count > 0)
                timerLevels.Add(new BoxView { HeightRequest = 1, Color = KineticLogPage.Line });
            timerLevels.Add(SettingRow($"{label} timer", choice));
        }
        timerVisibilityCard = Card(LocalizedHeading("Timer visibility"), timerLevels);
        Body.Add(timerVisibilityCard);
        timer.SelectedIndexChanged += (_, _) => UpdateRestFormat();
        automatic.OnColor = KineticLogPage.Lime;
        SemanticProperties.SetDescription(automatic, "Start rest timer after each set");
        var autoRow = SettingRow("Start rest after each set", automatic);
        rest.HorizontalTextAlignment = TextAlignment.Center;
        rest.FontFamily = "monospace";
        FilledControl.RemoveUnderline(rest);
        var stepper = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        stepper.Add(StepButton("−", -5), 0);
        stepper.Add(rest, 1);
        stepper.Add(StepButton("+", 5), 2);
        restTimerCard = Card(LocalizedHeading("Rest timer"), restLabel, Pill(stepper), autoRow);
        Body.Add(restTimerCard);
        plusTimersCard = Card(
            new Label { Text = "Custom timer controls", TextColor = KineticLogPage.Muted, FontAttributes = FontAttributes.Bold },
            new Label { Text = "Timer visibility, default rest duration and automatic rest", TextColor = KineticLogPage.Muted },
            RepPathPlusPage.LockedButton(Navigation, "custom timer controls"));
        Body.Add(plusTimersCard);
        ShowTimerAccess();

        var save = AppControls.Action("Save settings", SaveAsync);
        localize.Add(() => save.Text = AppLanguage.Text("Save settings"));
        Body.Add(save);
        AddResults();

        var links = new List<View>
        {
            LocalizedHeading("Account and help"),
            SettingsLink("Support", "settings_support.png", () => Navigation.PushAsync(new MemberSupportPage(api))),
            SettingsLink("Privacy", "settings_privacy.png", () => Navigation.PushAsync(new MemberPrivacyPage(api)))
        };
#if ANDROID
        var reminders = SettingsLink("Workout reminders", "settings_reminders.png", OpenWorkoutRemindersAsync);
        var plusReminders = SettingsLink("Workout reminders · Plus", "settings_reminders.png", OpenWorkoutRemindersAsync);
        links.Add(reminders);
        links.Add(plusReminders);
        refreshReminderAccess = () =>
        {
            reminders.IsVisible = api.HasActivePlusMembership;
            plusReminders.IsVisible = !api.HasActivePlusMembership;
        };
        refreshReminderAccess();
#endif
        Body.Add(Card(links.ToArray()));
        var legal = new VerticalStackLayout { Spacing = 7 };
        void RefreshInformationLinks()
        {
            var language = AppLanguage.Current;
            legal.FlowDirection = language.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            legal.Children.Clear();
            legal.Add(SettingsLink(language.PreviewLabel, "settings_privacy.png", () => Navigation.PushAsync(new MemberLanguagePage())));
            legal.Add(SettingsLink(language.Terms, "settings_privacy.png", () => Navigation.PushAsync(new MemberInformationPage(
                language.Terms, MemberInformation.Terms, "Preview draft · English"))));
            legal.Add(SettingsLink(language.Privacy, "settings_privacy.png", () => Navigation.PushAsync(new MemberInformationPage(
                language.Privacy, MemberInformation.Privacy, "Preview draft · English",
                AppControls.Action("Open privacy settings", () => Navigation.PushAsync(new MemberPrivacyPage(api)), primary: false)))));
            legal.Add(SettingsLink(language.Subscriptions, "settings_privacy.png", () => Navigation.PushAsync(new MemberInformationPage(
                language.Subscriptions, MemberInformation.Subscription, api.HasActivePlusMembership ? "Current access · Plus" : "Current access · Free",
                RepPathPlusPage.OpenButton(Navigation)))));
        }
        RefreshInformationLinks();
        localize.Add(() =>
        {
            weight.Title = AppLanguage.Text("Weight unit");
            distance.Title = AppLanguage.Text("Distance unit");
            timer.Title = AppLanguage.Text("Timer display");
            var selected = timer.SelectedIndex;
            timer.ItemsSource = new[] { AppLanguage.Text("Seconds"), AppLanguage.Text("Minutes and seconds") };
            timer.SelectedIndex = selected;
        });
        void ApplyLanguage()
        {
            Body.FlowDirection = AppLanguage.Current.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            foreach (var refresh in localize) refresh();
            UpdateRestFormat();
            RefreshInformationLinks();
        }
        Appearing += (_, _) => ApplyLanguage();
        Body.Add(Card(LocalizedHeading("Language and information"), legal));
        Body.Add(Card(LocalizedHeading("Share and feedback"),
            SettingsLink("Refer a friend", "settings_share.png", ShareAppAsync),
            SettingsLink("Feedback", "settings_feedback.png", () => Navigation.PushAsync(new MemberSupportPage(api, feedback: true))),
            SettingsLink("Rate RepPath", "settings_rate.png", RateAppAsync)));
    }

    private Label LocalizedHeading(string label)
    {
        var heading = Heading(label);
        localize.Add(() => heading.Text = AppLanguage.Text(label));
        return heading;
    }

    private View SettingRow(string label, View control)
    {
        var row = new Grid
        {
            MinimumHeightRequest = 48, ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        var caption = new Label { Text = label, VerticalOptions = LayoutOptions.Center };
        localize.Add(() =>
        {
            caption.Text = AppLanguage.Text(label);
            SemanticProperties.SetDescription(control, caption.Text);
        });
        row.Add(caption, 0);
        control.VerticalOptions = LayoutOptions.Center;
        row.Add(control, 1);
        return row;
    }

    private static View SettingsLink(string label, string icon, Func<Task> action)
    {
        var button = AppControls.Action(string.Empty, action, primary: false);
        button.MinimumHeightRequest = 58;
        SemanticProperties.SetDescription(button, label);

        var content = new Grid
        {
            Padding = new Thickness(10, 6, 14, 6),
            ColumnSpacing = 12,
            InputTransparent = true,
            ColumnDefinitions = { new(36), new(GridLength.Star), new(GridLength.Auto) }
        };
        AutomationProperties.SetExcludedWithChildren(content, true);
        content.Add(new Border
        {
            HeightRequest = 36,
            VerticalOptions = LayoutOptions.Center,
            BackgroundColor = Color.FromArgb("#2B3525"),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = new Image { Source = icon, WidthRequest = 20, HeightRequest = 20,
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
        }, 0);
        content.Add(new Label
        {
            Text = label, FontSize = 14, FontAttributes = FontAttributes.Bold,
            TextColor = KineticLogPage.Ink, VerticalOptions = LayoutOptions.Center
        }, 1);
        content.Add(new Label
        {
            Text = "›", FontSize = 22, TextColor = Color.FromArgb("#A8B4C6"),
            VerticalOptions = LayoutOptions.Center
        }, 2);

        return new Grid { Children = { button, content } };
    }

    private static Uri? StoreLink()
    {
        var configured = typeof(MemberAppSettingsPage).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(item => item.Key == "RepPathStoreUrl")?.Value;
        if (Uri.TryCreate(configured, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps)
            return link;
#if ANDROID
        return new Uri($"https://play.google.com/store/apps/details?id={Uri.EscapeDataString(AppInfo.Current.PackageName)}");
#else
        return null;
#endif
    }

    private async Task ShareAppAsync()
    {
        if (StoreLink() is not { } link)
        {
            await AppControls.ShowNoticeAsync(this, "App link unavailable", "The store link hasn’t been configured for this build.");
            return;
        }

        await Share.Default.RequestAsync(new ShareTextRequest { Title = "Refer a friend", Uri = link.AbsoluteUri });
    }

    private async Task RateAppAsync()
    {
        if (StoreLink() is not { } link)
        {
            await AppControls.ShowNoticeAsync(this, "Store listing unavailable", "The store link hasn’t been configured for this build.");
            return;
        }

        if (!await Launcher.Default.TryOpenAsync(link))
            await AppControls.ShowNoticeAsync(this, "Could not open the store", "Try again when a browser or app store is available.");
    }

    private View PickerField(AppSelectionField picker)
    {
        var key = picker.Title;
        var caption = Text(key);
        localize.Add(() => caption.Text = AppLanguage.Text(key));
        return new VerticalStackLayout { Spacing = 5, Children = { caption, picker } };
    }

    private Button StepButton(string glyph, int delta)
    {
        var button = TextAction(glyph, () =>
        {
            ExerciseLoggingDefaults.TryParseDuration(rest.Text, out var seconds);
            var display = new MemberAppSettings(TimerInMinutes: timer.SelectedIndex == 1);
            rest.Text = display.FormatDurationInput((int)Math.Clamp((long)(seconds ?? 60) + delta, 5, 900));
            return Task.CompletedTask;
        });
        button.Padding = 0;
        button.MinimumWidthRequest = 48;
        button.MinimumHeightRequest = 48;
        button.FontSize = 22;
        button.BackgroundColor = Colors.Transparent;
        button.TextColor = KineticLogPage.Ink;
        SemanticProperties.SetDescription(button, delta < 0 ? "Decrease rest by five seconds" : "Increase rest by five seconds");
        return button;
    }

    private static Border Pill(View content) => new()
    {
        BackgroundColor = Color.FromArgb("#1F2430"),
        Stroke = new SolidColorBrush(Color.FromArgb("#384151")),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 },
        Padding = new Thickness(8, 0),
        Content = content
    };

#if ANDROID
    private readonly Action refreshReminderAccess;

    private Task OpenWorkoutRemindersAsync() => RunAsync(async () =>
    {
        var profile = await api.GetAsync<FitnessPlatform.Contracts.Profiles.UserProfileResponse>("api/profiles/me");
        api.HasActivePlusMembership = profile.HasActivePlusMembership;
        refreshReminderAccess();
        if (!profile.HasActivePlusMembership)
            WorkoutReminderReceiver.Disable();

        await Navigation.PushAsync(profile.HasActivePlusMembership
            ? new WorkoutReminderPage(api)
            : new RepPathPlusPage());
    }, "Could not check your membership. Try again.");
#endif

    private void ShowTimerAccess()
    {
        timerVisibilityCard.IsVisible = api.HasActivePlusMembership;
        restTimerCard.IsVisible = api.HasActivePlusMembership;
        plusTimersCard.IsVisible = !api.HasActivePlusMembership;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ShowTimerAccess();
#if ANDROID
        refreshReminderAccess();
#endif
        if (AppControls.HasOpenPanel(this)) return;
        await RunAsync(async () =>
        {
            var settings = await api.GetAsync<MemberAppSettings>(Route);
            weight.SelectedIndex = settings.UsePounds ? 1 : 0;
            distance.SelectedIndex = settings.UseMiles ? 1 : 0;
            timer.SelectedIndex = settings.TimerInMinutes ? 1 : 0;
            automatic.IsToggled = settings.AutoRestTimer;
            foreach (var (level, _, choice) in timerChoices)
                choice.IsToggled = settings.ShowsTimer(level);
            rest.Text = settings.FormatDurationInput(settings.DefaultRestSeconds);
            UpdateRestFormat();
        }, "Could not load settings.");
    }

    private void UpdateRestFormat()
    {
        var display = new MemberAppSettings(TimerInMinutes: timer.SelectedIndex == 1);
        restLabel.Text = $"{AppLanguage.Text("Default rest")} ({display.DurationInputUnit})";
        SemanticProperties.SetDescription(rest, restLabel.Text);
        if (ExerciseLoggingDefaults.TryParseDuration(rest.Text, out var seconds) && seconds.HasValue)
            rest.Text = display.FormatDurationInput(seconds.Value);
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (weight.SelectedIndex < 0 || distance.SelectedIndex < 0 || timer.SelectedIndex < 0 ||
            !ExerciseLoggingDefaults.TryParseDuration(rest.Text, out var seconds) || seconds is not (>= 5 and <= 900))
        {
            var display = new MemberAppSettings(TimerInMinutes: timer.SelectedIndex == 1);
            Results.Add(Text($"Choose units and a rest time from {display.FormatTimer(5)} to {display.FormatTimer(900)}."));
            return;
        }
        await api.SaveSettingsAsync(new MemberAppSettings(weight.SelectedIndex == 1, distance.SelectedIndex == 1,
            timer.SelectedIndex == 1, automatic.IsToggled, seconds.Value)
        {
            TimerLevels = timerChoices.Where(option => option.Choice.IsToggled)
                .Aggregate(WorkoutTimerLevels.None, (levels, option) => levels | option.Level)
        });
        Results.Add(Text(AppLanguage.Text("Settings saved.")));
    }, "Could not save settings.");
}
