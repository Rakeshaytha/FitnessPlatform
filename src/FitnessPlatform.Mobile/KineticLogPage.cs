using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;
using Microsoft.Maui.Controls.Shapes;

namespace FitnessPlatform.Mobile;

internal abstract class KineticLogPage(string title) : MemberContentPage(title)
{
    internal static readonly Color Canvas = Color.FromArgb("#0B0D10");
    internal static readonly Color Surface = Color.FromArgb("#151921");
    internal static readonly Color Raised = Color.FromArgb("#1F2430");
    internal static readonly Color Lime = Color.FromArgb("#C6F432");
    internal static readonly Color Ink = Color.FromArgb("#F8FAFC");
    internal static readonly Color Muted = Color.FromArgb("#A3AEC0");
    internal static readonly Color Line = Color.FromArgb("#303848");
    internal static readonly Color Cyan = Color.FromArgb("#38BDF8");
    internal static readonly Color Green = Color.FromArgb("#22C55E");

    protected void SetLogLayout(WorkoutRestCountdown rest)
    {
        BackgroundColor = Canvas;

        Shell.SetBackgroundColor(this, Canvas);
        Shell.SetForegroundColor(this, Ink);
        Shell.SetTitleColor(this, Ink);
        Body.Padding = new Thickness(16, 16, 16, 20);

        var dock = rest.CreateDock();
        var layout = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            BackgroundColor = Canvas
        };
        var scroll = (ScrollView)Content;
        Content = null;
        layout.Add(scroll, 0, 0);
        layout.Add(dock, 0, 1);
        Content = layout;
        StyleLog(Body);
    }

    internal static void StyleLog(View view)
    {
        switch (view)
        {
            case Border border:
                border.BackgroundColor = Surface;
                border.Stroke = new SolidColorBrush(border.StrokeThickness >= 2 ? Lime : Line);
                if (border.Content is View content) StyleLog(content);
                break;
            case Layout layout:
                foreach (var child in layout.Children.OfType<View>()) StyleLog(child);
                break;
            case Label label:
                label.TextColor = label.StyleId == "CompletedSet" ? Green : label.FontSize <= 13 ? Muted : Ink;
                break;
            case Entry entry:
                entry.TextColor = Ink;
                entry.PlaceholderColor = Muted;
                break;
            case Picker picker:
                picker.TextColor = Ink;
                picker.TitleColor = Muted;
                break;
            case Button button:
                button.BackgroundColor = Lime;
                button.TextColor = Canvas;
                button.FontAttributes = FontAttributes.Bold;
                button.CornerRadius = 12;
                button.MinimumHeightRequest = 46;
                break;
            case ImageButton icon:
                icon.BackgroundColor = Raised;
                if (icon.Source is FontImageSource source)
                    source.Color = Ink;
                break;
            case ProgressBar progress:
                progress.ProgressColor = Lime;
                break;
            case Switch toggle:
                toggle.OnColor = Lime;
                break;
        }
    }

    protected static string FormatSet(MemberAppSettings settings, LoggedExerciseSet values) => string.Join("  ·  ",
        new[]
        {
            values.WeightKg is decimal weight ? settings.FormatWeight(weight) : null,
            values.Reps is int reps ? $"{reps} reps" : null,
            values.DurationSeconds is int seconds ? settings.FormatTimer(seconds) : null,
            values.DistanceMeters is decimal distance ? settings.FormatDistance(distance) : null
        }.OfType<string>());

    protected static Label CompletedMark() => new()
    {
        Text = "✓", StyleId = "CompletedSet", TextColor = Green, FontSize = 19,
        FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center
    };
}
