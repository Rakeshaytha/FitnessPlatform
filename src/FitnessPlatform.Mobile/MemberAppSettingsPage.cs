using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class MemberAppSettingsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Picker weight = new() { Title = "Weight unit", ItemsSource = new[] { "Kilograms (kg)", "Pounds (lb)" } };
    private readonly Picker distance = new() { Title = "Distance unit", ItemsSource = new[] { "Kilometres (km)", "Miles (mi)" } };
    private readonly Picker timer = new() { Title = "Timer display", ItemsSource = new[] { "Seconds", "Minutes and seconds" } };
    private readonly Switch automatic = new();
    private readonly (WorkoutTimerLevels Level, string Label, CheckBox Choice)[] timerChoices =
    [
        (WorkoutTimerLevels.Workout, "Workout", new()),
        (WorkoutTimerLevels.Exercise, "Exercise", new()),
        (WorkoutTimerLevels.Set, "Set", new()),
        (WorkoutTimerLevels.Rep, "Rep", new()),
        (WorkoutTimerLevels.Rest, "Rest", new())
    ];
    private readonly Entry rest = new() { Keyboard = Keyboard.Text };
    private readonly Label restLabel = Text("Default rest");
    private const string Route = "api/member/settings";

    public MemberAppSettingsPage(MemberTrainingApi api) : base("Settings")
    {
        this.api = api;
        Body.Children.RemoveAt(0);
        Body.Add(Card(Heading("Units & Display"),
            PickerField(weight), PickerField(distance), PickerField(timer)));
        var timerLevels = new VerticalStackLayout { Spacing = 4 };
        foreach (var (_, label, choice) in timerChoices)
        {
            SemanticProperties.SetDescription(choice, $"{label} timer");
            timerLevels.Add(new HorizontalStackLayout
            {
                Spacing = 6,
                Children = { choice, new Label { Text = label, VerticalOptions = LayoutOptions.Center } }
            });
        }
        Body.Add(Card(Heading("Show timers for"), timerLevels));
        timer.SelectedIndexChanged += (_, _) => UpdateRestFormat();
        automatic.OnColor = KineticLogPage.Lime;
        SemanticProperties.SetDescription(automatic, "Start rest timer after each set");
        var autoRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 12 };
        autoRow.Add(Text("Start rest timer after each set"), 0);
        autoRow.Add(automatic, 1);
        rest.HorizontalTextAlignment = TextAlignment.Center;
        rest.FontFamily = "monospace";
        FilledControl.RemoveUnderline(rest);
        var stepper = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        stepper.Add(StepButton("−", -5), 0);
        stepper.Add(rest, 1);
        stepper.Add(StepButton("+", 5), 2);
        Body.Add(Card(Heading("Rest Timer"), restLabel, Pill(stepper), autoRow));

        var save = TextAction("Save Settings", SaveAsync);
        save.MinimumHeightRequest = 52;
        save.HorizontalOptions = LayoutOptions.Fill;
        save.CornerRadius = 26;
        Body.Add(save);
        Body.Add(TextAction("Privacy", () => Navigation.PushAsync(new MemberPrivacyPage(api))));
#if ANDROID
        Body.Add(TextAction("Workout reminders", () => Navigation.PushAsync(new WorkoutReminderPage())));
#endif
        AddResults();
    }

    private static View PickerField(Picker picker)
    {
        var label = Text(picker.Title);
        SemanticProperties.SetDescription(picker, picker.Title);
        picker.MinimumHeightRequest = 48;
        picker.Margin = new Thickness(0, 0, 24, 0);
        FilledControl.RemoveUnderline(picker);
        var chevron = Text("⌄");
        chevron.HorizontalOptions = LayoutOptions.End;
        chevron.VerticalOptions = LayoutOptions.Center;
        chevron.InputTransparent = true;
        var pill = Pill(new Grid { Children = { picker, chevron } });
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => picker.Focus();
        pill.GestureRecognizers.Add(tap);
        return new VerticalStackLayout { Spacing = 5, Children = { label, pill } };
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

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RunAsync(async () =>
        {
            var settings = await api.GetAsync<MemberAppSettings>(Route);
            weight.SelectedIndex = settings.UsePounds ? 1 : 0;
            distance.SelectedIndex = settings.UseMiles ? 1 : 0;
            timer.SelectedIndex = settings.TimerInMinutes ? 1 : 0;
            automatic.IsToggled = settings.AutoRestTimer;
            foreach (var (level, _, choice) in timerChoices)
                choice.IsChecked = settings.ShowsTimer(level);
            rest.Text = settings.FormatDurationInput(settings.DefaultRestSeconds);
            UpdateRestFormat();
        }, "Could not load settings.");
    }

    private void UpdateRestFormat()
    {
        var display = new MemberAppSettings(TimerInMinutes: timer.SelectedIndex == 1);
        restLabel.Text = $"Default rest ({display.DurationInputUnit})";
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
            TimerLevels = timerChoices.Where(option => option.Choice.IsChecked)
                .Aggregate(WorkoutTimerLevels.None, (levels, option) => levels | option.Level)
        });
        Results.Add(Text("Settings saved."));
    }, "Could not save settings.");
}
