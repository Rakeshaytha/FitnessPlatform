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

        var scroll = (ScrollView)Content;
        var layout = new Grid
        {
            BackgroundColor = Canvas,
            RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
        };
        Content = null;
        layout.Add(scroll, 0, 0);
        var (countdown, readyPopup) = rest.CreateRestViews();
        layout.Add(countdown, 0, 1);
        layout.Add(readyPopup, 0, 0);
        Grid.SetRowSpan(readyPopup, 2);
        readyPopup.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(VisualElement.IsVisible)) return;
            scroll.InputTransparent = readyPopup.IsVisible;
            AutomationProperties.SetExcludedWithChildren(scroll, readyPopup.IsVisible);
        };
        Content = layout;
        StyleLog(Body);
    }

    internal static void StyleLog(View view)
    {
        switch (view)
        {
            case Border border:
                if (!ExerciseCardView.ApplyDayPalette(border))
                {
                    border.BackgroundColor = border.StyleId switch
                    {
                        "SetTimerPanel" or "SavedSetRow" => Raised,
                        "ExerciseLogStatusChip" => Color.FromArgb("#163224"),
                        _ => Surface
                    };
                    border.Stroke = new SolidColorBrush(border.StrokeThickness >= 2 ? Lime : Line);
                }
                if (border.Content is View content) StyleLog(content);
                break;
            case Layout layout:
                foreach (var child in layout.Children.OfType<View>()) StyleLog(child);
                break;
            case Label { StyleId: "ExerciseLogProgress" } progress:
                progress.TextColor = Muted;
                break;
            case Label { StyleId: "ActiveExerciseStatus" } active:
                active.TextColor = Color.FromArgb("#86EFAC");
                break;
            case Label { StyleId: "PreviousExerciseSet" } previous:
                previous.TextColor = Cyan;
                break;
            case Label { StyleId: ExerciseCardView.DayStatusStyle }:
                break;
            case Label label:
                label.TextColor = label.FontSize <= 13 ? Muted : Ink;
                break;
            case Entry entry:
                entry.TextColor = Ink;
                entry.PlaceholderColor = Muted;
                break;
            case Button button when button.StyleId != "AppButton":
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

    protected static Border SavedSetRow(Label summary, View? action = null)
    {
        summary.VerticalOptions = LayoutOptions.Center;
        var row = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }
        };
        row.Add(summary, 0);
        if (action is not null) row.Add(action, 1);
        return new Border
        {
            Content = row, HorizontalOptions = LayoutOptions.Fill, MinimumHeightRequest = 48,
            BackgroundColor = Raised, Stroke = Line, StyleId = "SavedSetRow",
            StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(8, 2)
        };
    }

}
