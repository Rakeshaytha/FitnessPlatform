namespace FitnessPlatform.Mobile;

internal static class ExerciseSection
{
    public static Border WearableBadge()
    {
        var label = new Label { Text = "Wearable sync", FontSize = 12, FontAttributes = FontAttributes.Bold };
        label.SetDynamicResource(Label.TextColorProperty, "PrimaryDarkText");
        return WearableLabelSurface(label, "Primary", new Thickness(8, 4), LayoutOptions.Start);
    }

    public static Border WearableFilter(View toggle)
    {
        var label = new Label { Text = "Wearable sync only", FontAttributes = FontAttributes.Bold };
        label.TextColor = Color.FromArgb("#94A3B8");
        return WearableLabelSurface(WorkoutIcon.Header(label, toggle), "Secondary", new Thickness(10, 4), LayoutOptions.Fill);
    }

    private static Border WearableLabelSurface(View content, string colorKey, Thickness padding, LayoutOptions alignment)
    {
        var border = new Border
        {
            Content = content,
            Padding = padding,
            HorizontalOptions = alignment,
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
        border.SetDynamicResource(VisualElement.BackgroundColorProperty, colorKey);
        return border;
    }

    public static Border Band(string title, string icon, bool progress)
    {
        var ink = Color.FromArgb("#F8FAFC");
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
            BackgroundColor = Color.FromArgb(progress ? "#1F2430" : "#1F2430"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
    }
}
