namespace FitnessPlatform.Mobile;

internal static class ExerciseSection
{
    public static Border Band(string title, string icon, bool progress)
    {
        var ink = Color.FromArgb("#84321F");
        var mark = new Label { Text = icon, TextColor = ink, FontSize = 18, VerticalOptions = LayoutOptions.Center };
        var heading = MemberContentPage.Heading(title, 17);
        heading.TextColor = ink;
        heading.VerticalOptions = LayoutOptions.Center;

        var row = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }
        };
        row.Add(mark, 0);
        row.Add(heading, 1);
        return new Border
        {
            Content = row, Padding = new Thickness(10, 7), StrokeThickness = 0,
            BackgroundColor = Color.FromArgb(progress ? "#F8E4D9" : "#F8ECE3"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
    }
}
