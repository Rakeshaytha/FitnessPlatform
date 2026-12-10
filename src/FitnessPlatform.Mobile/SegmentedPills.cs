namespace FitnessPlatform.Mobile;

internal sealed class SegmentedPills : Border
{
    private readonly Button[] segments;

    public SegmentedPills(IReadOnlyList<string> labels, Func<int, Task> select)
    {
        var row = new Grid { ColumnSpacing = 2 };
        segments = new Button[labels.Count];
        for (var index = 0; index < labels.Count; index++)
        {
            var selection = index;
            var button = MemberContentPage.TextAction(labels[index], () => select(selection));
            AppControls.StyleButton(button, labels[index]);
            button.CornerRadius = 22;
            button.Padding = new Thickness(9, 4);
            button.MinimumHeightRequest = 44;
            button.FontSize = 13;
            segments[index] = button;
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            row.Add(button, index);
        }
        Content = row;
        Padding = 3;
        StrokeThickness = 0;
        BackgroundColor = KineticLogPage.Raised;
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 25 };
        Select(-1);
    }

    public void Select(int index)
    {
        for (var segment = 0; segment < segments.Length; segment++)
            SetSelected(segments[segment], segment == index);
    }

    public static void SetSelected(Button button, bool selected)
    {
        button.BackgroundColor = selected ? KineticLogPage.Lime : KineticLogPage.Raised;
        button.TextColor = selected ? KineticLogPage.Canvas : KineticLogPage.Muted;
        SemanticProperties.SetDescription(button, selected ? $"{button.Text}, selected" : button.Text);
    }
}
