namespace FitnessPlatform.Mobile;

internal static class FilledControl
{
    public static Border Surface(View control)
    {
        var border = new Border
        {
            Content = control, Padding = new Thickness(10, 0),
            BackgroundColor = Color.FromArgb("#1F2430"),
            Stroke = new SolidColorBrush(Color.FromArgb("#384151")),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }
        };
        control.MinimumHeightRequest = 44;
        RemoveUnderline(control);
        HighlightFocus(control, border);
        return border;
    }

    public static View Field(string caption, View control)
    {
        SemanticProperties.SetDescription(control, caption);
        return new VerticalStackLayout
        {
            Spacing = 4,
            Children = { new Label { Text = caption, FontSize = 13 }, Surface(control) }
        };
    }

    public static Grid Columns(params View[] views)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        foreach (var view in views)
        {
            var column = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            grid.Add(view, column);
        }
        return grid;
    }

    public static void RemoveUnderline(VisualElement control)
    {
#if ANDROID
        void Update()
        {
            if (control.Handler?.PlatformView is Android.Widget.TextView field)
                field.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
        }
        control.HandlerChanged += (_, _) => Update();
        Update();
#endif
    }

    public static void HighlightFocus(VisualElement control, Border surface)
    {
        control.Focused += (_, _) => surface.Stroke = new SolidColorBrush(KineticLogPage.Lime);
        var normal = surface.Stroke;
        control.Unfocused += (_, _) => surface.Stroke = normal;
    }
}
