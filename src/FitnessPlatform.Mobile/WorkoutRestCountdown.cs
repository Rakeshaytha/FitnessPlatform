using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutRestCountdown : HorizontalStackLayout
{
    private readonly Switch automatic = new();
    private MemberAppSettings settings = new();
    private DateTimeOffset? deadline;
    private int totalSeconds;
    private bool ready;
    private string? savedSet;
    private Func<Task>? undoSet;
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

    public void StartIfEnabled(int plannedSeconds = 0, string? summary = null, Func<Task>? undo = null)
    {
        if (!IsVisible || !automatic.IsToggled) return;
        ready = false;
        savedSet = summary;
        undoSet = undo;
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
        ready = false;
        savedSet = null;
        undoSet = null;
        refreshDock?.Invoke();
    }

    public void DismissReady()
    {
        if (Remaining == 0) Stop();
    }

    public static void ConfirmSet()
    {
        try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); }
        catch (Exception error) when (error is FeatureNotSupportedException or PermissionException) { }
    }

    private static async Task SignalReadyAsync()
    {
        ConfirmSet();
        await Task.Delay(140);
        ConfirmSet();
    }

    public (View Countdown, View ReadyPopup) CreateRestViews()
    {
        var countdown = new Label
        {
            FontSize = 30, TextColor = KineticLogPage.Lime, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center, FontFamily = "monospace"
        };
        var extend = MemberContentPage.TextAction("+15 s", () => { Extend(); return Task.CompletedTask; });
        var skip = MemberContentPage.TextAction("Skip", () =>
        {
            deadline = null;
            ready = true;
            refreshDock?.Invoke();
            return Task.CompletedTask;
        });
        foreach (var button in new[] { extend, skip })
        {
            button.BackgroundColor = KineticLogPage.Raised;
            button.TextColor = KineticLogPage.Ink;
            button.CornerRadius = 10;
            button.MinimumHeightRequest = 44;
        }

        var summary = new Label { TextColor = KineticLogPage.Ink };
        var undo = AppControls.Action("Undo", () => undoSet?.Invoke() ?? Task.CompletedTask, primary: false);
        var confirmation = WorkoutIcon.Header(summary, undo);
        var caption = new Label { Text = "Rest", TextColor = KineticLogPage.Muted };
        var ring = new RestRing(this);
        var dial = new GraphicsView { Drawable = ring, InputTransparent = true };
        var face = new Grid { HeightRequest = 126, WidthRequest = 126, HorizontalOptions = LayoutOptions.Center };
        countdown.HorizontalTextAlignment = TextAlignment.Center;
        face.Add(dial);
        face.Add(countdown);
        var panel = new Border
        {
            Content = new VerticalStackLayout { Spacing = 6, Children = { confirmation, WorkoutIcon.Header(caption, extend, skip), face } },
            BackgroundColor = KineticLogPage.Surface, Stroke = new SolidColorBrush(KineticLogPage.Lime),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Margin = new Thickness(16, 0, 16, 8), Padding = new Thickness(10, 6), IsVisible = false
        };
        var readySummary = new Label { TextColor = KineticLogPage.Ink };
        var dismiss = AppControls.Action("Dismiss", () => { Stop(); return Task.CompletedTask; });
        var readyCard = new Border
        {
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children = { readySummary, MemberContentPage.Heading("Ready for the next set", 17), dismiss }
            },
            BackgroundColor = KineticLogPage.Surface, Stroke = KineticLogPage.Lime,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = 16, Margin = 24, MaximumWidthRequest = 420,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };
        var backdrop = new BoxView { Color = Color.FromArgb("#99000000") };
        AutomationProperties.SetIsInAccessibleTree(backdrop, false);
        var readyPopup = new Grid { IsVisible = false, Children = { backdrop, readyCard } };
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        void Refresh()
        {
            var remaining = Remaining;
            if (remaining == 0 && deadline.HasValue)
            {
                deadline = null;
                ready = true;
                if (panel.IsLoaded) _ = SignalReadyAsync();
            }
            panel.IsVisible = remaining > 0;
            var showReady = ready && !readyPopup.IsVisible;
            readySummary.Text = savedSet;
            readySummary.IsVisible = !string.IsNullOrWhiteSpace(savedSet);
            readyPopup.IsVisible = ready;
            if (showReady && readyPopup.IsLoaded) SemanticScreenReader.Announce("Ready for the next set");
            confirmation.IsVisible = !string.IsNullOrWhiteSpace(savedSet);
            undo.IsVisible = undoSet is not null;
            summary.Text = savedSet;

            if (!panel.IsVisible)
            {
                timer.Stop();
                return;
            }

            countdown.Text = settings.FormatTimer(remaining);
            extend.Text = "+15 sec";
            dial.Invalidate();
            if (!timer.IsRunning && panel.IsLoaded) timer.Start();
        }
        refreshDock = Refresh;
        timer.Tick += (_, _) => Refresh();
        panel.Loaded += (_, _) => Refresh();
        panel.Unloaded += (_, _) => timer.Stop();
        return (panel, readyPopup);
    }
    private sealed class RestRing(WorkoutRestCountdown owner) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            const float inset = 6;
            var size = Math.Min(dirtyRect.Width, dirtyRect.Height) - inset * 2;
            if (size <= 0) return;
            canvas.StrokeSize = 6;
            canvas.StrokeColor = KineticLogPage.Line;
            canvas.DrawEllipse(inset, inset, size, size);
            canvas.StrokeColor = KineticLogPage.Lime;
            var sweep = 360f * (float)owner.Progress;
            if (sweep >= 359.9f) canvas.DrawEllipse(inset, inset, size, size);
            else if (sweep > 0) canvas.DrawArc(inset, inset, size, size, 90, 90 - sweep, true, false);
        }
    }
}
