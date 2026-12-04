using System.Diagnostics;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutElapsedControl : VerticalStackLayout
{
    public WorkoutElapsedControl(string title, MemberAppSettings settings, bool showTenths = false,
        Action<int>? useTime = null, DateTime? startedAtUtc = null, DateTime? endedAtUtc = null,
        int excludedSeconds = 0, ExerciseElapsedClock? exerciseClock = null)
    {
        Spacing = 4;
        var stopwatch = new Stopwatch();
        var readout = new Label { FontAttributes = FontAttributes.Bold };
        Add(readout);
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(showTenths ? 100 : 1000);
        var toggle = new Button { Text = "Start" };
        var reset = new Button { Text = "Reset" };
        var apply = new Button { Text = "Use time" };
        SemanticProperties.SetDescription(toggle, $"Start or pause {title}");
        bool IsRunning() => exerciseClock is { } clock
            ? !clock.IsPaused && !endedAtUtc.HasValue
            : startedAtUtc.HasValue ? !endedAtUtc.HasValue : stopwatch.IsRunning;
        void Refresh()
        {
            var elapsed = exerciseClock?.ElapsedSeconds(DateTime.UtcNow, endedAtUtc) ??
                (startedAtUtc is { } start
                    ? ((endedAtUtc ?? DateTime.UtcNow) - start).TotalSeconds - excludedSeconds
                    : stopwatch.Elapsed.TotalSeconds);
            var seconds = (int)Math.Clamp(elapsed, 0, 86400);
            var display = showTenths ? $"{Math.Floor(elapsed * 10) / 10:0.0} s" : settings.FormatTimer(seconds);
            readout.Text = $"{title} · {display}";
            toggle.Text = IsRunning() ? "Pause" : exerciseClock is not null || elapsed > 0 ? "Resume" : "Start";
            reset.IsVisible = elapsed > 0;
            apply.IsVisible = useTime is not null && seconds > 0;
        }
        timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            if (IsRunning())
                timer.Start();
        };
        Unloaded += (_, _) => timer.Stop();

        if (exerciseClock is { } clock && !endedAtUtc.HasValue)
        {
            SemanticProperties.SetDescription(toggle, "Pause or resume exercise timer");
            toggle.Clicked += (_, _) =>
            {
                clock.Toggle(DateTime.UtcNow);
                if (IsRunning()) timer.Start();
                else timer.Stop();
                Refresh();
            };
            Add(toggle);
        }
        else if (!startedAtUtc.HasValue)
        {
            toggle.Clicked += (_, _) =>
            {
                if (stopwatch.IsRunning)
                {
                    stopwatch.Stop();
                    timer.Stop();
                }
                else
                {
                    stopwatch.Start();
                    timer.Start();
                }
                Refresh();
            };
            reset.Clicked += (_, _) =>
            {
                stopwatch.Reset();
                timer.Stop();
                Refresh();
            };
            apply.Clicked += (_, _) =>
            {
                stopwatch.Stop();
                timer.Stop();
                useTime?.Invoke((int)Math.Min(86400, stopwatch.Elapsed.TotalSeconds));
                Refresh();
            };
            Add(new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Children = { toggle, reset, apply } });
        }
        Refresh();
    }
}
