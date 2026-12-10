using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class SetTimingControls : VerticalStackLayout
{
    public SetTimingControls(SetTiming timing, MemberAppSettings settings, WorkoutRestCountdown? rest,
        ExerciseElapsedClock? exerciseClock, Action<int>? useTime)
    {
        Spacing = 6;
        var showSet = settings.ShowsTimer(WorkoutTimerLevels.Set) || settings.ShowsTimer(WorkoutTimerLevels.Rep);
        var use = new Button { IsVisible = false };
        AppControls.StyleButton(use, "Use time", primary: false);
        use.MinimumHeightRequest = 44;
        use.FontSize = 13;
        use.Clicked += (_, _) =>
        {
            if (timing.ElapsedSeconds is int seconds) useTime?.Invoke(seconds);
        };
        var showsRep = settings.ShowsTimer(WorkoutTimerLevels.Rep);
        var setTime = new Label { FontSize = 30, FontFamily = "monospace", FontAttributes = FontAttributes.Bold };
        var exerciseTotal = new Label { FontSize = 12, FontFamily = "monospace", TextColor = KineticLogPage.Muted };
        var exerciseToggle = new ImageButton { WidthRequest = 44, HeightRequest = 44, Padding = 10, CornerRadius = 12 };
        exerciseToggle.IsVisible = exerciseClock is not null;
        exerciseTotal.IsVisible = exerciseClock is not null;
        exerciseToggle.Clicked += (_, _) => exerciseClock?.Toggle(DateTime.UtcNow);
        var toggle = new Button();
        var more = WorkoutIcon.Create("⋯", "Set timer options", async () =>
        {
            if (Window?.Page is not Page page) return;
            if (await AppControls.ChooseAsync(page, "Set timer", "Cancel", null, "Reset timer") == "Reset timer")
            {
                timing.Reset();
                RefreshReadout();
            }
        });
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(showsRep ? 100 : 1000);

        void RefreshReadout()
        {
            var elapsed = showsRep ? settings.FormatTimerWithTenths(timing.Elapsed.TotalSeconds) : settings.FormatTimer(timing.ElapsedSeconds ?? 0);
            var remaining = rest?.Remaining ?? 0;
            var resting = remaining > 0;
            setTime.IsVisible = showSet && !resting;
            setTime.Text = elapsed;
            if (exerciseClock is { } clock)
            {
                exerciseTotal.Text = $"Total {settings.FormatTimer((int)Math.Min(int.MaxValue, clock.ElapsedSeconds(DateTime.UtcNow)))}";
                if (clock.IsPaused) exerciseTotal.Text += " · Paused";
            }
            use.IsVisible = showSet && !resting && useTime is not null && timing.ElapsedSeconds is > 0;
        }

        void Refresh()
        {
            RefreshReadout();
            var caption = !timing.HasStarted ? "Start set" : timing.IsRunning ? "Stop set" : "Resume set";
            if (toggle.Text != caption)
            {
                AppControls.StyleButton(toggle, caption, primary: !timing.IsRunning);
                toggle.MinimumHeightRequest = 44;
                toggle.FontSize = 13;
                toggle.Padding = new Thickness(8, 4);
            }
            if (exerciseClock is { } clock)
            {
                var action = clock.IsPaused ? "Resume exercise timer" : "Pause exercise timer";
                if (!string.Equals(SemanticProperties.GetDescription(exerciseToggle), action, StringComparison.Ordinal))
                {
                    exerciseToggle.Source = WorkoutIcon.Image(clock.IsPaused ? "▶" : "Ⅱ", primary: true);
                    exerciseToggle.BackgroundColor = KineticLogPage.Raised;
                    WorkoutIcon.Describe(exerciseToggle, action);
                }
            }
            toggle.IsVisible = showSet && !timing.IsExercisePaused && (rest?.Remaining ?? 0) == 0;
            more.IsVisible = toggle.IsVisible && timing.HasStarted;
            if (!IsVisible || !NeedsRefresh()) timer.Stop();

        }

        bool NeedsRefresh() => (rest?.Remaining ?? 0) > 0 || timing.IsRunning || exerciseClock is { IsPaused: false };

        timer.Tick += (_, _) => Refresh();
        void SyncExercisePause()
        {
            timing.SetExercisePaused(exerciseClock?.IsPaused == true);
            Refresh();
            if (IsVisible && NeedsRefresh())
                timer.Start();
        }

        Loaded += (_, _) =>
        {
            if (exerciseClock is not null) exerciseClock.Changed += SyncExercisePause;
            SyncExercisePause();
        };
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(IsVisible)) return;
            if (!IsVisible) timing.Stop();
            Refresh();
            if (IsLoaded && IsVisible && NeedsRefresh()) timer.Start();
        };
        Unloaded += (_, _) =>
        {
            if (exerciseClock is not null) exerciseClock.Changed -= SyncExercisePause;
            timing.Stop();
            timer.Stop();
        };
        toggle.Clicked += (_, _) =>
        {
            if (!timing.HasStarted) rest?.DismissReady();
            timing.Toggle();
            if (timing.IsRunning) timer.Start();
            Refresh();
        };
        var label = new Label { Text = "Set time", FontSize = 11, IsVisible = showSet, TextColor = KineticLogPage.Muted };
        var display = new VerticalStackLayout { Spacing = 1, Children = { label, setTime, exerciseTotal } };
        var controls = new HorizontalStackLayout
        {
            Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { toggle, exerciseToggle }
        };
        var strip = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }
        };
        strip.Add(display, 0);
        strip.Add(controls, 1);
        Add(new Border
        {
            Content = strip,
            StyleId = "SetTimerPanel",
            Padding = 10,
            Stroke = KineticLogPage.Line,
            BackgroundColor = KineticLogPage.Raised,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }
        });
        var utilities = new HorizontalStackLayout { Spacing = 6, Children = { use, more } };
        Add(utilities);
        utilities.IsVisible = use.IsVisible || more.IsVisible;
        use.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(IsVisible)) utilities.IsVisible = use.IsVisible || more.IsVisible; };
        more.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(IsVisible)) utilities.IsVisible = use.IsVisible || more.IsVisible; };
        Refresh();
    }
}
