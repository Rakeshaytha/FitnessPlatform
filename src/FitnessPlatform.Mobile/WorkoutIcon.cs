namespace FitnessPlatform.Mobile;

internal static class WorkoutIcon
{
    public static ImageSource Image(string glyph, bool primary = false) => new FontImageSource
    {
        Glyph = glyph, Size = 24, Color = primary ? Colors.White : Color.FromArgb("#16304B")
    };

    public static ImageButton Create(string glyph, string label, Func<Task> action, bool primary = false)
    {
        var button = new ImageButton
        {
            Source = Image(glyph, primary),
            WidthRequest = 48, HeightRequest = 48, Padding = 11, CornerRadius = 12,
            BackgroundColor = primary ? Color.FromArgb("#185784") : Color.FromArgb("#EAF3FB")
        };
        Describe(button, label);
        button.Clicked += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            try { await action(); }
            finally { button.IsEnabled = true; }
        };
        return button;
    }

    public static void Describe(ImageButton button, string label)
    {
        SemanticProperties.SetDescription(button, label);
        ToolTipProperties.SetText(button, label);
    }

    public static Grid Header(View content, params View[] actions)
    {
        var controls = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
        foreach (var action in actions)
            controls.Add(action);
        var row = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        content.VerticalOptions = LayoutOptions.Center;
        row.Add(content, 0);
        row.Add(controls, 1);
        return row;
    }
}
