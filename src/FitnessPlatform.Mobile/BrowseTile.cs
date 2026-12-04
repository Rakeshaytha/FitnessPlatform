namespace FitnessPlatform.Mobile;

internal static class BrowseTile
{
    public static View Create(string label, string? imageUrl, string glyph, Func<Task> open)
    {
        var icon = WorkoutIcon.Create(glyph, label, open);
        if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var photo) && photo.Scheme == Uri.UriSchemeHttps)
        {
            icon.Source = ImageSource.FromUri(photo);
            icon.Padding = 0;
            icon.Aspect = Aspect.AspectFill;
            icon.Clip = new Microsoft.Maui.Controls.Shapes.RoundRectangleGeometry(new CornerRadius(12), new Rect(0, 0, 88, 66));
        }
        icon.WidthRequest = 88;
        icon.HeightRequest = 66;
        icon.HorizontalOptions = LayoutOptions.Center;

        var caption = MemberContentPage.Text(label);
        caption.HorizontalTextAlignment = TextAlignment.Center;
        AutomationProperties.SetIsInAccessibleTree(caption, false);
        return MemberContentPage.Card(icon, caption);
    }

    public static Grid Grid(IReadOnlyList<View> tiles)
    {
        var grid = new Grid
        {
            ColumnSpacing = 10, RowSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        for (var index = 0; index < tiles.Count; index++)
        {
            if (index % 2 == 0)
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(tiles[index], index % 2, index / 2);
        }
        return grid;
    }

    public static string ExercisePhoto(string directory) =>
        $"https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/{directory}/0.jpg";
}
