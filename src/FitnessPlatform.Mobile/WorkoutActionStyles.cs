using Microsoft.Maui.Controls.StyleSheets;

namespace FitnessPlatform.Mobile;

internal static class WorkoutActionStyles
{
    public static StyleSheet Sheet { get; } = StyleSheet.FromString("""
        .workout-substitute {
            background-color: #132831;
            color: #8ADEE9;
            border-color: #306271;
        }

        .workout-skip {
            background-color: #282133;
            color: #E7C6FB;
            border-color: #503C5C;
        }

        .workout-progress {
            background-color: #202A1A;
            color: #D9F78D;
            border-color: #465A2D;
        }
        """);

    public static Button Create(string label, string icon, Color iconColor, string styleClass, Func<Task> action)
    {
        var button = AppControls.Action(label, action, primary: false);
        button.ClearValue(VisualElement.BackgroundColorProperty);
        button.ClearValue(Button.TextColorProperty);
        button.ClearValue(Button.BorderColorProperty);
        button.StyleClass = [styleClass];
        button.FontSize = 14;
        button.Padding = new Thickness(8, 6);
        button.ImageSource = new FontImageSource { Glyph = icon, Color = iconColor, Size = 18 };
        button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 5);
        return button;
    }

    public static Button Substitute(Func<Task> action) =>
        Create("Find substitute", "⇄", Color.FromArgb("#8ADEE9"), "workout-substitute", action);

    public static Button Skip(Func<Task> action) =>
        Create("Skip exercise", "↷", Color.FromArgb("#E7C6FB"), "workout-skip", action);

    public static Button Progress(Func<Task> action) =>
        Create("Exercise progress  ▾", "↗", Color.FromArgb("#D9F78D"), "workout-progress", action);
}
