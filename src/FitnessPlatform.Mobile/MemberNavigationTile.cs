namespace FitnessPlatform.Mobile;

internal static class MemberNavigationTile
{
    private static readonly Color Ink = Color.FromArgb("#F8FAFC");
    private static readonly Color Surface = Color.FromArgb("#1F2430");

    public static Button Create(string icon, string label, Func<Task> navigate) =>
        Create(new FontImageSource { Glyph = icon, Color = Ink, Size = 23 }, label, navigate);

    public static Button Create(ImageSource icon, string label, Func<Task> navigate)
    {
        var tile = new Button
        {
            Text = label,
            ImageSource = icon,
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 12),
            TextColor = Ink,
            BackgroundColor = Surface,
            CornerRadius = 14,
            MinimumHeightRequest = 54,
            Padding = new Thickness(14, 8)
        };
        SemanticProperties.SetDescription(tile, label);
        WorkoutIcon.AddMotion(tile, tile);
        tile.Clicked += async (_, _) =>
        {
            if (!tile.IsEnabled)
                return;
            tile.IsEnabled = false;
            try { await navigate(); }
            finally { tile.IsEnabled = true; }
        };
        return tile;
    }
}
