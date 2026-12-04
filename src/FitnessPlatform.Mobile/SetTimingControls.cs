using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class SetTimingControls : VerticalStackLayout
{
    public SetTimingControls(SetTiming timing, MemberAppSettings settings, WorkoutRestCountdown? rest,
        ExerciseElapsedClock? exerciseClock, Action<int>? useTime)
    {
        Spacing = 4;
        var showSet = settings.ShowsTimer(WorkoutTimerLevels.Set) || settings.ShowsTimer(WorkoutTimerLevels.Rep);
        var use = new Button { Text = "Use time", MinimumHeightRequest = 48, IsVisible = false };
        use.Clicked += (_, _) =>
        {
            if (timing.ElapsedSeconds is int seconds) useTime?.Invoke(seconds);
        };
        var showsRep = settings.ShowsTimer(WorkoutTimerLevels.Rep);
        var setTime = new Label { FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        var toggle = new ImageButton { WidthRequest = 48, HeightRequest = 48, Padding = 11, CornerRadius = 12 };
        var more = WorkoutIcon.Create("⋯", "Set timer options", async () =>
        {
            if (Window?.Page is not Page page) return;
            if (await page.DisplayActionSheetAsync("Set timer", "Cancel", null, "Reset timer") == "Reset timer")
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
            setTime.Text = timing.IsExercisePaused ? "Exercise paused" : $"Set time · {elapsed}";
            use.IsVisible = showSet && !resting && useTime is not null && timing.ElapsedSeconds is > 0;
        }

        void Refresh()
        {
            RefreshReadout();
            toggle.Source = WorkoutIcon.Image(timing.IsRunning ? "Ⅱ" : "▶", primary: true);
            toggle.BackgroundColor = KineticLogPage.Raised;
            WorkoutIcon.Describe(toggle, timing.IsRunning ? "Pause set timer" : "Resume set timer");
            toggle.IsVisible = more.IsVisible = showSet && timing.HasStarted && !timing.IsExercisePaused && (rest?.Remaining ?? 0) == 0;
            if (!IsVisible || ((rest?.Remaining ?? 0) == 0 && (!showSet || timing.IsExercisePaused || (timing.HasStarted && !timing.IsRunning)))) timer.Stop();
        }

        void UpdateTiming()
        {
            if (IsVisible && showSet) timing.StartWhenReady((rest?.Remaining ?? 0) > 0);
            Refresh();
        }

        timer.Tick += (_, _) => UpdateTiming();
        void SyncExercisePause()
        {
            timing.SetExercisePaused(exerciseClock?.IsPaused == true);
            UpdateTiming();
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
            UpdateTiming();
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
            timing.Toggle();
            if (timing.IsRunning) timer.Start();
            Refresh();
        };
        Add(WorkoutIcon.Header(setTime, toggle, more));
        Add(use);
        Refresh();
    }
}
