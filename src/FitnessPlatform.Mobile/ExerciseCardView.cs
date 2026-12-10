using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal static class ExerciseCardView
{
    internal static Border Create(View heading, View body, int? position = null, bool active = false, string? dayStatus = null)
    {
        var card = MemberContentPage.Card(position is int number ? NumberedHeading(number, heading, active) : heading, body);
        if (active) card.StrokeThickness = 2;
        card.StyleId = dayStatus;
        ApplyDayPalette(card);
        return card;
    }

    internal const string DayStatusStyle = "ExerciseDayStatus";

    private static (string Surface, string Border, string Text)? DayPalette(string? status) => status switch
    {
        "Completed" => ("#142720", "#43835F", "#86EFAC"),
        "InProgress" => ("#2C2118", "#976C3B", "#FCD49A"),
        "Pending" => ("#172333", "#3D566F", "#BFDBFE"),
        _ => null
    };

    internal static bool ApplyDayPalette(Border card)
    {
        if (DayPalette(card.StyleId) is not { } colors) return false;
        card.BackgroundColor = Color.FromArgb(colors.Surface);
        card.Stroke = Color.FromArgb(colors.Border);
        return true;
    }

    internal static Label DayStatus(WorkoutSessionExerciseResponse exercise)
    {
        var status = new Label { Text = WorkoutDayLogging.Status(exercise), FontSize = 13 };
        if (DayPalette(exercise.Status) is { } colors)
        {
            status.StyleId = DayStatusStyle;
            status.TextColor = Color.FromArgb(colors.Text);
            status.FontAttributes = FontAttributes.Bold;
        }
        return status;
    }

    internal static Border SetProgress(int logged, int target)
    {
        var progress = target > 0 ? Math.Clamp((float)logged / target, 0, 1) : 0;
        var caption = new Label
        {
            Text = target > 0 ? $"{logged}/{target} sets logged" : $"{logged} sets logged",
            StyleId = "ExerciseLogProgress", FontSize = 13, VerticalOptions = LayoutOptions.Center
        };
        var dial = new GraphicsView
        {
            Drawable = new SetProgressRing(progress), WidthRequest = 18, HeightRequest = 18,
            VerticalOptions = LayoutOptions.Center, InputTransparent = true
        };
        AutomationProperties.SetIsInAccessibleTree(dial, false);
        return new Border
        {
            StyleId = "SetTimerPanel", Stroke = KineticLogPage.Line, BackgroundColor = KineticLogPage.Raised,
            Padding = new Thickness(8, 4), HorizontalOptions = LayoutOptions.Start,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = new HorizontalStackLayout { Spacing = 5, Children = { caption, dial } }
        };
    }

    private sealed class SetProgressRing(float progress) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            var size = Math.Min(bounds.Width, bounds.Height) - 4;
            if (size <= 0) return;
            canvas.StrokeSize = 2;
            canvas.StrokeColor = KineticLogPage.Line;
            canvas.DrawEllipse(2, 2, size, size);
            canvas.StrokeColor = KineticLogPage.Lime;
            if (progress >= 1) canvas.DrawEllipse(2, 2, size, size);
            else if (progress > 0) canvas.DrawArc(2, 2, size, size, 90, 90 - 360 * progress, true, false);
        }
    }

    private static View NumberedHeading(int position, View description, bool active = false)
    {
        var badge = new Border
        {
            Padding = new Thickness(7, 5), MinimumWidthRequest = 38, VerticalOptions = LayoutOptions.Center,
            BackgroundColor = active ? KineticLogPage.Lime : KineticLogPage.Raised, StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = new Label { Text = position.ToString("00"), HorizontalTextAlignment = TextAlignment.Center,
                FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = active ? KineticLogPage.Canvas : KineticLogPage.Ink }
        };
        SemanticProperties.SetDescription(badge, $"Exercise {position}");
        var row = new Grid { ColumnSpacing = 9,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        row.Add(badge, 0);
        row.Add(description, 1);
        return row;
    }
}
