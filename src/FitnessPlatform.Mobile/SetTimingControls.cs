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
        var use = new Button { Text = "Use time", MinimumHeightRequest = 48, IsVisible = false };
        use.Clicked += (_, _) =>
        {
            if (timing.ElapsedSeconds is int seconds) useTime?.Invoke(seconds);
        };
        var showsRep = settings.ShowsTimer(WorkoutTimerLevels.Rep);
        var setTime = new Label { FontSize = 32, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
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
            setTime.Text = timing.IsExercisePaused ? "Exercise paused" : elapsed;
            use.IsVisible = showSet && !resting && useTime is not null && timing.ElapsedSeconds is > 0;
        }

        void Refresh()
        {
            RefreshReadout();
            var caption = !timing.HasStarted ? "Start set" : timing.IsRunning ? "Pause set timer" : "Resume set timer";
            AppControls.StyleButton(toggle, caption, primary: !timing.HasStarted);
            toggle.IsVisible = showSet && !timing.IsExercisePaused && (rest?.Remaining ?? 0) == 0;
            more.IsVisible = toggle.IsVisible && timing.HasStarted;
            if ((rest?.Remaining ?? 0) == 0 && !timing.IsRunning) timer.Stop();

        }

        timer.Tick += (_, _) => Refresh();
        void SyncExercisePause()
        {
            timing.SetExercisePaused(exerciseClock?.IsPaused == true);
            Refresh();
            if (IsVisible && ((rest?.Remaining ?? 0) > 0 || (showSet && !timing.IsExercisePaused && (timing.IsRunning || !timing.HasStarted))))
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
            if (IsLoaded && IsVisible && ((rest?.Remaining ?? 0) > 0 || (showSet && !timing.IsExercisePaused && (timing.IsRunning || !timing.HasStarted)))) timer.Start();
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
        var label = new Label { Text = "Set time", TextColor = KineticLogPage.Muted };
        var display = new VerticalStackLayout { Spacing = 2, Children = { label, setTime } };
        setTime.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsVisible)) display.IsVisible = setTime.IsVisible;
        };
        display.IsVisible = setTime.IsVisible;
        Add(WorkoutIcon.Header(display, more));
        Add(toggle);
        Add(use);
        Refresh();
    }
}
