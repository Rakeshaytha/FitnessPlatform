using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutRestCountdown : VerticalStackLayout
{
    private readonly Switch automatic = new();
    private readonly Label status = new();
    private readonly VerticalStackLayout controls = new() { Spacing = 8, IsVisible = false };
    private readonly IDispatcherTimer timer;
    private MemberAppSettings settings = new();
    private DateTimeOffset? deadline;
    public bool IsResting => deadline > DateTimeOffset.UtcNow;

    public WorkoutRestCountdown()
    {
        Spacing = 8;
        timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) => Refresh();
        automatic.Toggled += (_, args) =>
        {
            if (!args.Value) Stop();
        };
        SemanticProperties.SetDescription(automatic, "Automatic rest timer");
        Add(new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "Automatic rest timer" }, automatic } });
        Add(status);
        controls.Add(MemberContentPage.TextAction("Add 15 seconds", () =>
        {
            if (deadline is { } end)
            {
                var now = DateTimeOffset.UtcNow;
                deadline = (end > now ? end : now).AddSeconds(15);
                timer.Start();
                Refresh();
            }
            return Task.CompletedTask;
        }));
        controls.Add(MemberContentPage.TextAction("Skip rest", () =>
        {
            Stop();
            return Task.CompletedTask;
        }));
        Add(controls);
        Stop();
    }

    public void ApplySettings(MemberAppSettings value)
    {
        settings = value;
        IsVisible = value.ShowsTimer(WorkoutTimerLevels.Rest);
        automatic.IsToggled = value.AutoRestTimer;
        if (deadline.HasValue) Refresh();
        else Stop();
    }

    public void StartIfEnabled(int plannedSeconds = 0)
    {
        if (!IsVisible || !automatic.IsToggled) return;
        deadline = DateTimeOffset.UtcNow.AddSeconds(plannedSeconds > 0 ? plannedSeconds : settings.DefaultRestSeconds);
        controls.IsVisible = true;
        timer.Start();
        Refresh();
    }

    public void Stop()
    {
        timer.Stop();
        deadline = null;
        controls.IsVisible = false;
        status.Text = $"Default rest · {settings.FormatTimer(settings.DefaultRestSeconds)}";
    }

    private void Refresh()
    {
        if (deadline is not { } end) return;
        var seconds = (int)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalSeconds);
        status.Text = seconds > 0 ? $"Rest remaining · {settings.FormatTimer(seconds)}" : "Rest complete";
        if (seconds <= 0) timer.Stop();
    }
}
