using FitnessPlatform.Contracts.Profiles;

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
    private readonly Entry rest = new() { Keyboard = Keyboard.Numeric, Placeholder = "Default rest (seconds)" };
    private const string Route = "api/member/settings";

    public MemberAppSettingsPage(MemberTrainingApi api) : base("Settings")
    {
        this.api = api;
        foreach (var picker in new[] { weight, distance, timer })
        {
            Body.Add(Text(picker.Title));
            Body.Add(picker);
        }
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
        Body.Add(Text("Default rest (seconds)"));
        Body.Add(rest);
        Body.Add(new HorizontalStackLayout { Spacing = 10, Children = { Text("Start rest timer after each set"), automatic } });
        SemanticProperties.SetDescription(automatic, "Start rest timer after each set");
        Body.Add(Action("Save settings", SaveAsync));
        AddResults();
    }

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
            rest.Text = settings.DefaultRestSeconds.ToString();
        }, "Could not load settings.");
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (weight.SelectedIndex < 0 || distance.SelectedIndex < 0 || timer.SelectedIndex < 0 ||
            !int.TryParse(rest.Text, out var seconds) || seconds is < 5 or > 900)
        {
            Results.Add(Text("Choose units and a rest time from 5 to 900 seconds."));
            return;
        }
        await api.SaveSettingsAsync(new MemberAppSettings(weight.SelectedIndex == 1, distance.SelectedIndex == 1,
            timer.SelectedIndex == 1, automatic.IsToggled, seconds)
        {
            TimerLevels = timerChoices.Where(option => option.Choice.IsChecked)
                .Aggregate(WorkoutTimerLevels.None, (levels, option) => levels | option.Level)
        });
        Results.Add(Text("Settings saved."));
    }, "Could not save settings.");
}
