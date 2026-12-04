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
        readout.VerticalOptions = LayoutOptions.Center;
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(showTenths ? 100 : 1000);
        var toggle = new ImageButton { WidthRequest = 48, HeightRequest = 48, Padding = 11, CornerRadius = 12 };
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
            var seconds = (int)Math.Clamp(elapsed, 0, startedAtUtc.HasValue || exerciseClock is not null ? int.MaxValue : 86400);
            var display = showTenths ? settings.FormatTimerWithTenths(elapsed) : settings.FormatTimer(seconds);
            readout.Text = $"{title} · {display}";
            toggle.Source = WorkoutIcon.Image(IsRunning() ? "Ⅱ" : "▶", primary: true);
            toggle.BackgroundColor = KineticLogPage.Raised;
            WorkoutIcon.Describe(toggle, IsRunning() ? $"Pause {title.ToLowerInvariant()}" : $"Start or resume {title.ToLowerInvariant()}");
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
            Add(new HorizontalStackLayout { Spacing = 8, Children = { readout, toggle } });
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
            Add(readout);
            Add(new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Children = { toggle, reset, apply } });
        }
        else Add(readout);
        Refresh();
    }
}
