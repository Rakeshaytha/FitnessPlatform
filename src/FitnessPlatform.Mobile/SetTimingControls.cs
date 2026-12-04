using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class SetTimingControls : VerticalStackLayout
{
    public SetTimingControls(SetTiming timing, MemberAppSettings settings, Func<bool>? isResting,
        ExerciseElapsedClock? exerciseClock)
    {
        Spacing = 4;
        var showsSet = settings.ShowsTimer(WorkoutTimerLevels.Set);
        var showsRep = settings.ShowsTimer(WorkoutTimerLevels.Rep);
        var setTime = new Label { IsVisible = showsSet, FontAttributes = FontAttributes.Bold };
        var repTime = new Label { IsVisible = showsRep };
        var lastRep = new Label();
        var waiting = new Label { Text = "Starts after rest" };
        var toggle = new Button();
        var reset = new Button { Text = "Reset" };
        var complete = new Button { Text = "Rep complete" };
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(showsRep ? 100 : 1000);

        void Refresh()
        {
            setTime.Text = $"Set time · {settings.FormatTimer(timing.ElapsedSeconds ?? 0)}";
            repTime.Text = $"Rep {timing.CompletedReps + 1} · {timing.CurrentRep.TotalSeconds:0.0} s";
            lastRep.IsVisible = showsRep && timing.LastRep.HasValue;
            lastRep.Text = timing.LastRep is { } last ? $"Last rep · {last.TotalSeconds:0.0} s" : "";
            toggle.Text = timing.IsRunning ? "Pause" : "Resume";
            toggle.IsVisible = timing.HasStarted && !timing.IsExercisePaused;
            waiting.Text = timing.IsExercisePaused ? "Exercise paused" : "Starts after rest";
            waiting.IsVisible = timing.IsExercisePaused || !timing.HasStarted;
            reset.IsVisible = timing.HasStarted && !timing.IsExercisePaused;
            complete.IsVisible = showsRep && timing.IsRunning;
            if (!IsVisible || timing.IsExercisePaused || (timing.HasStarted && !timing.IsRunning)) timer.Stop();
        }

        void UpdateTiming()
        {
            if (IsVisible) timing.StartWhenReady(isResting?.Invoke() == true);
            Refresh();
        }

        timer.Tick += (_, _) => UpdateTiming();
        void SyncExercisePause()
        {
            timing.SetExercisePaused(exerciseClock?.IsPaused == true);
            UpdateTiming();
            if (IsVisible && !timing.IsExercisePaused && (timing.IsRunning || !timing.HasStarted))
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
            if (IsLoaded && IsVisible && !timing.IsExercisePaused && (timing.IsRunning || !timing.HasStarted)) timer.Start();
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
        reset.Clicked += (_, _) => { timing.Reset(); Refresh(); };
        complete.Clicked += (_, _) => { timing.CompleteRep(); Refresh(); };
        Add(setTime);
        Add(repTime);
        Add(lastRep);
        Add(waiting);
        Add(new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Children = { toggle, reset, complete } });
        Refresh();
    }
}
