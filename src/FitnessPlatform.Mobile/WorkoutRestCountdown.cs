using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutRestCountdown : HorizontalStackLayout
{
    private readonly Switch automatic = new();
    private MemberAppSettings settings = new();
    private DateTimeOffset? deadline;
    private int totalSeconds;
    private Action? refreshDock;

    public int Remaining => deadline is { } end
        ? Math.Max(0, (int)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalSeconds)) : 0;
    public double Progress => totalSeconds > 0 ? Math.Clamp((double)Remaining / totalSeconds, 0, 1) : 0;

    public WorkoutRestCountdown()
    {
        Spacing = 8;
        automatic.Toggled += (_, args) => { if (!args.Value) Stop(); };
        SemanticProperties.SetDescription(automatic, "Automatic rest timer");
        Add(new Label { Text = "Automatic rest timer", VerticalOptions = LayoutOptions.Center });
        Add(automatic);
    }

    public void ApplySettings(MemberAppSettings value)
    {
        settings = value;
        IsVisible = value.ShowsTimer(WorkoutTimerLevels.Rest);
        automatic.IsToggled = value.AutoRestTimer;
        if (!IsVisible) Stop();
        else refreshDock?.Invoke();
    }

    public void StartIfEnabled(int plannedSeconds = 0)
    {
        if (!IsVisible || !automatic.IsToggled) return;
        totalSeconds = plannedSeconds > 0 ? plannedSeconds : settings.DefaultRestSeconds;
        deadline = DateTimeOffset.UtcNow.AddSeconds(totalSeconds);
        refreshDock?.Invoke();
    }

    public void Extend()
    {
        if (Remaining <= 0) return;
        deadline = deadline?.AddSeconds(15);
        totalSeconds += 15;
        refreshDock?.Invoke();
    }

    public void Stop()
    {
        deadline = null;
        refreshDock?.Invoke();
    }

    public View CreateDock()
    {
        var countdown = new Label
        {
            TextColor = KineticLogPage.Lime, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center, FontFamily = "monospace"
        };
        var extend = MemberContentPage.TextAction("+15 s", () => { Extend(); return Task.CompletedTask; });
        var skip = MemberContentPage.TextAction("Skip", () => { Stop(); return Task.CompletedTask; });
        foreach (var button in new[] { extend, skip })
        {
            button.BackgroundColor = KineticLogPage.Raised;
            button.TextColor = KineticLogPage.Ink;
            button.CornerRadius = 10;
            button.MinimumHeightRequest = 44;
        }

        var progress = new ProgressBar { ProgressColor = KineticLogPage.Lime };
        var dock = new Border
        {
            Content = new VerticalStackLayout { Spacing = 6, Children = { WorkoutIcon.Header(countdown, extend, skip), progress } },
            BackgroundColor = KineticLogPage.Surface, Stroke = new SolidColorBrush(KineticLogPage.Lime),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Margin = new Thickness(16, 0, 16, 8), Padding = new Thickness(10, 6), IsVisible = false
        };
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        void Refresh()
        {
            var remaining = Remaining;
            dock.IsVisible = remaining > 0;
            if (!dock.IsVisible)
            {
                timer.Stop();
                return;
            }

            countdown.Text = $"Rest · {settings.FormatTimer(remaining)}";
            extend.Text = $"+{settings.FormatTimer(15)}";
            progress.Progress = Progress;
            if (!timer.IsRunning && dock.IsLoaded) timer.Start();
        }
        refreshDock = Refresh;
        timer.Tick += (_, _) => Refresh();
        dock.Loaded += (_, _) => Refresh();
        dock.Unloaded += (_, _) => timer.Stop();
        return dock;
    }
}
