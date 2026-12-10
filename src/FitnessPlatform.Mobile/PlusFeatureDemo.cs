namespace FitnessPlatform.Mobile;

internal sealed class PlusFeatureDemo : VerticalStackLayout
{
    internal enum Feature { Timers, Reminders, Export, Library, Offline, Analytics, Plans, Ai, Connect }

    private sealed record DemoStep(string Icon, string Title, string Value, string Detail, double Progress);
    private static readonly Color Accent = KineticLogPage.Lime;
    private readonly DemoStep[] frames;
    private readonly Label icon = new() { FontSize = 28, TextColor = Accent, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label title = new() { FontSize = 16, TextColor = KineticLogPage.Ink, FontAttributes = FontAttributes.Bold };
    private readonly Label value = new() { FontSize = 24, TextColor = Accent, FontAttributes = FontAttributes.Bold };
    private readonly Label detail = new() { FontSize = 13, TextColor = KineticLogPage.Muted };
    private readonly Label counter = new() { FontSize = 12, TextColor = KineticLogPage.Muted, VerticalOptions = LayoutOptions.Center };
    private readonly ProgressBar progress = new() { ProgressColor = Accent };
    private readonly Border preview;
    private readonly Button playback;
    private readonly bool reducedMotion = ReduceMotion();
    private int index;
    private bool playing;
    private IDispatcherTimer? timer;

    private PlusFeatureDemo(Feature feature, bool planned)
    {
        frames = Storyboard(feature);
        Spacing = 12;
        Add(new Label { Text = planned ? "Planned feature preview" : "Feature preview",
            FontSize = 12, TextColor = KineticLogPage.Muted });
        var banner = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new(42), new(GridLength.Star) } };
        banner.Add(icon, 0);
        banner.Add(title, 1);
        var scene = new VerticalStackLayout { Spacing = 10, Children = { banner, value, detail, progress } };
        preview = new Border
        {
            BackgroundColor = Color.FromArgb("#192431"), Stroke = KineticLogPage.Line,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            MinimumHeightRequest = 165, Padding = 14, Content = scene
        };
        AutomationProperties.SetIsInAccessibleTree(icon, false);
        Add(preview);

        playback = AppControls.Action("Play", () =>
        {
            if (playing) Pause();
            else
            {
                if (index == frames.Length - 1) ShowFrame(0, animate: false);
                Play();
            }
            return Task.CompletedTask;
        }, primary: false);
        playback.IsVisible = !reducedMotion;
        var next = AppControls.Action("Next step", () =>
        {
            Pause();
            ShowFrame((index + 1) % frames.Length, animate: !reducedMotion);
            return Task.CompletedTask;
        }, primary: false);
        Add(WorkoutIcon.Header(counter, playback, next));
        ShowFrame(0, animate: false);

        Loaded += (_, _) =>
        {
            if (reducedMotion || timer is not null) return;
            var clock = Dispatcher.CreateTimer();
            clock.Interval = TimeSpan.FromSeconds(2.2);
            clock.Tick += Advance;
            timer = clock;
            Play();
        };
        Unloaded += (_, _) => Stop();
    }

    internal static async Task ShowAsync(Page owner, string title, Feature feature, bool planned)
    {
        if (AppControls.HasOpenPanel(owner)) return;
        var demo = new PlusFeatureDemo(feature, planned);
        var close = new Button();
        AppControls.StyleButton(close, "Close");
        try { await AppControls.ShowPanelAsync(owner, title, demo, close, closeInHeader: true); }
        finally { demo.Stop(); }
    }

    private void Advance(object? sender, EventArgs args)
    {
        if (index < frames.Length - 1)
            ShowFrame(index + 1, animate: true);
        else
            Pause();
    }

    private void ShowFrame(int step, bool animate)
    {
        index = step;
        var frame = frames[index];
        icon.Text = frame.Icon;
        title.Text = frame.Title;
        value.Text = frame.Value;
        detail.Text = frame.Detail;
        counter.Text = $"{index + 1} / {frames.Length}";
        var priorProgress = progress.Progress;
        progress.Progress = frame.Progress;
        UpdatePlayback();

        preview.AbortAnimation("DemoEntrance");
        preview.Opacity = 1;
        if (animate)
            new Animation(amount =>
            {
                preview.Opacity = .58 + .42 * amount;
                progress.Progress = priorProgress + (frame.Progress - priorProgress) * amount;
            }, 0, 1)
                .Commit(preview, "DemoEntrance", length: 240, easing: Easing.CubicOut);
    }

    private void Play()
    {
        if (timer is null) return;
        playing = true;
        timer.Start();
        UpdatePlayback();
    }

    private void Pause()
    {
        timer?.Stop();
        playing = false;
        UpdatePlayback();
    }

    private void Stop()
    {
        Pause();
        if (timer is not null) timer.Tick -= Advance;
        timer = null;
        preview.AbortAnimation("DemoEntrance");
        preview.Opacity = 1;
    }

    private void UpdatePlayback() =>
        playback.Text = playing ? "Pause" : index == frames.Length - 1 ? "Replay" : "Play";

    private static bool ReduceMotion()
    {
#if ANDROID
        return !global::Android.Animation.ValueAnimator.AreAnimatorsEnabled();
#elif IOS
        return UIKit.UIAccessibility.IsReduceMotionEnabled;
#else
        return true;
#endif
    }

    private static DemoStep[] Storyboard(Feature feature) => feature switch
    {
        Feature.Timers =>
        [
            new("◷", "Rest settings", "1:30", "Auto-start after each set", 0),
            new("＋", "Set logged", "1:30", "Rest timer starts", 1),
            new("◷", "Rest countdown", "1:29", "Next set after rest", .97)
        ],
        Feature.Reminders =>
        [
            new("▦", "Workout reminders", "Mon · Wed · Fri", "Training days selected", .33),
            new("◷", "Reminder time", "6:30 PM", "Schedule saved", .67),
            new("↗", "RepPath reminder", "Time to train", "Open today's workout", 1)
        ],
        Feature.Export =>
        [
            new("▦", "Workout data export", "Last 30 days", "Date range selected", .33),
            new("⇩", "Export workout log", "Preparing file", "Sets · Reps · Weight", .67),
            new("↗", "Export ready", "Workout log", "Open or share", 1)
        ],
        Feature.Library =>
        [
            new("⌕", "Exercise library", "Strength", "Browse the full catalog", .33),
            new("☷", "Equipment filter", "Dumbbells", "Exercises for your equipment", .67),
            new("＋", "Dumbbell row", "Add to plan", "Back · Strength", 1)
        ],
        Feature.Offline =>
        [
            new("▤", "Guide & muscles", "Dumbbell row", "Images and instructions", .33),
            new("⇩", "Save guide", "Downloading", "Preparing the offline guide", .67),
            new("●", "Offline guide", "Ready offline", "Open without a connection", 1)
        ],
        Feature.Analytics =>
        [
            new("↗", "Squat progress", "40 kg", "First recorded session", .57),
            new("↗", "Squat progress", "50 kg", "Following session", .71),
            new("★", "Squat progress", "60 kg", "Heaviest recorded set", 1)
        ],
        Feature.Plans =>
        [
            new("▦", "Strength plan", "2 of 4 days", "Weekly target", .5),
            new("▦", "Full-body plan", "3 of 3 days", "Weekly target", 1),
            new("⇄", "Compare plans", "50%  →  100%", "Share of weekly target met", 1)
        ],
        Feature.Ai =>
        [
            new("✧", "AI workout recap", "Review consent", "You choose whether to share workout data", .33),
            new("↗", "Sample workout", "3 sets · 24 reps", "Illustrative recap input", .67),
            new("✧", "Sample AI recap", "2 more reps", "Compared with the previous workout", 1)
        ],
        Feature.Connect =>
        [
            new("↔", "Connected workouts", "Choose a source", "Supported wearable or health app", .33),
            new("⇩", "Indoor rowing", "18 min · 2.4 km", "Review before importing", .67),
            new("◷", "Workout history", "Rowing imported", "Distance and duration saved", 1)
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(feature))
    };
}
