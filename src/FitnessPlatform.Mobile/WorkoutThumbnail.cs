namespace FitnessPlatform.Mobile;

internal static class WorkoutThumbnail
{
    public static View NextTo(string? imageUrl, View content)
    {
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return content;

        var layout = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(new GridLength(68)), new ColumnDefinition(GridLength.Star) }
        };
        layout.Add(new Image { Source = ImageSource.FromUri(uri), HeightRequest = 64, Aspect = Aspect.AspectFill }, 0);
        layout.Add(content, 1);
        return layout;
    }
}
