namespace FitnessPlatform.Mobile;

internal static class MemberNavigationTile
{
    private static readonly Color Ink = Color.FromArgb("#16304B");
    private static readonly Color Surface = Color.FromArgb("#EAF3FB");

    public static Button Create(string icon, string label, Func<Task> navigate)
    {
        var tile = new Button
        {
            Text = label,
            ImageSource = new FontImageSource { Glyph = icon, Color = Ink, Size = 23 },
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 12),
            TextColor = Ink,
            BackgroundColor = Surface,
            CornerRadius = 14,
            MinimumHeightRequest = 54,
            Padding = new Thickness(14, 8)
        };
        SemanticProperties.SetDescription(tile, label);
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
