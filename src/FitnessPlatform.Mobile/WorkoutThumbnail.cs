namespace FitnessPlatform.Mobile;

internal static class WorkoutThumbnail
{
    public static View NextTo(string? imageUrl, View content)
    {
        if (MemberPhotoPicker.PhotoSource(imageUrl) is not { } source)
            return content;

        var layout = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(new GridLength(68)), new ColumnDefinition(GridLength.Star) }
        };
        layout.Add(Photo(source, 68, 64), 0);
        layout.Add(content, 1);
        return layout;
    }

    public static View HistorySlot(string? imageUrl, View content)
    {
        var slot = new Border
        {
            WidthRequest = 64, HeightRequest = 64, Padding = 0, StrokeThickness = 0,
            VerticalOptions = LayoutOptions.Center,
            BackgroundColor = Color.FromArgb("#1F2430"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = MemberPhotoPicker.PhotoSource(imageUrl) is { } source
                ? Photo(source, 64, 64)
                : new Image { Source = "history_dumbbell.png", WidthRequest = 28, HeightRequest = 28,
                    HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
        };
        AutomationProperties.SetIsInAccessibleTree(slot, false);
        var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new(new GridLength(64)), new(GridLength.Star) } };
        row.Add(slot, 0);
        row.Add(content, 1);
        return row;
    }

    public static Image Photo(Uri uri, double width, double height) => Photo(ImageSource.FromUri(uri), width, height);

    public static Image Photo(ImageSource source, double width, double height) => new()
    {
        Source = source,
        WidthRequest = width, HeightRequest = height, Aspect = Aspect.AspectFill,
        VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center,
        Clip = new Microsoft.Maui.Controls.Shapes.RoundRectangleGeometry(new CornerRadius(12), new Rect(0, 0, width, height))
    };
}
