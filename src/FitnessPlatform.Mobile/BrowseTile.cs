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

    internal static Grid FeatureGrid(Page owner, IReadOnlyList<(string Name, string? WorkoutType, int Count, Func<Task> Open)> categories)
    {
        var grid = new Grid { ColumnSpacing = 9, RowSpacing = 9 };
        var tiles = categories.Select((category, index) => Feature(owner, category, index == 0)).ToArray();
        if (tiles.Length == 0) return grid;
        var columns = 0;
        Arrange(2);
        for (var i = 0; i < tiles.Length; i++) grid.Children.Add(tiles[i]);

        grid.SizeChanged += (_, _) =>
        {
            if (grid.Width > 0) Arrange(grid.Width < 280 ? 1 : grid.Width >= 660 ? 3 : 2);
        };
        return grid;

        void Arrange(int next)
        {
            if (columns == next) return;
            columns = next;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            for (var column = 0; column < columns; column++)
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Microsoft.Maui.Controls.Grid.SetColumnSpan(tiles[0], columns);
            for (var index = 1; index < tiles.Length; index++)
            {
                var column = (index - 1) % columns;
                if (column == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Microsoft.Maui.Controls.Grid.SetColumn(tiles[index], column);
                Microsoft.Maui.Controls.Grid.SetColumnSpan(tiles[index], column == 0 && index == tiles.Length - 1 ? columns : 1);
                Microsoft.Maui.Controls.Grid.SetRow(tiles[index], 1 + (index - 1) / columns);
            }
        }
    }

    private static Border Feature(Page owner, (string Name, string? WorkoutType, int Count, Func<Task> Open) category, bool featured)
    {
        var name = category.Name is "Outdoors training" ? "Outdoor training" : category.Name;
        var descriptor = Description(name);
        var surface = new Grid { MinimumHeightRequest = featured ? 112 : 142 };
        var action = AppControls.Action(name, category.Open, primary: false);
        action.BackgroundColor = Colors.Transparent;
        action.BorderWidth = 0;
        action.TextColor = Colors.Transparent;
        action.HorizontalOptions = LayoutOptions.Fill;
        action.VerticalOptions = LayoutOptions.Fill;
        var count = $"{category.Count:N0} {(category.Count == 1 ? "plan" : "plans")}";
        SemanticProperties.SetDescription(action, $"Browse {name}, {count}");
        surface.Children.Add(action);

        var figure = new TrainingCategoryFigure(name, category.WorkoutType, featured ? 106 : 73, featured);
        if (featured)
        {
            void Play(object? sender, EventArgs args) => figure.Start();
            void Pause(object? sender, EventArgs args) => figure.Stop();
            figure.Loaded += (_, _) => { owner.Appearing += Play; owner.Disappearing += Pause; };
            figure.Unloaded += (_, _) => { owner.Appearing -= Play; owner.Disappearing -= Pause; };
        }
        var disc = new Border
        {
            BackgroundColor = Color.FromArgb("#242F3E"), StrokeThickness = 0,
            WidthRequest = featured ? 106 : 73, HeightRequest = featured ? 106 : 73,
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }, Content = figure
        };
        var title = MemberContentPage.Heading(name, featured ? 19 : 15);
        title.TextColor = KineticLogPage.Ink;
        var badge = new Border
        {
            Padding = new Thickness(7, 3), StrokeThickness = 0, HorizontalOptions = LayoutOptions.Start,
            BackgroundColor = Color.FromArgb("#153344"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = new Label { Text = count, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = KineticLogPage.Cyan }
        };
        var labels = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { title, badge } };
        if (descriptor is not null)
            labels.Add(new Label { Text = descriptor, FontSize = 12, TextColor = KineticLogPage.Muted });

        var content = new Grid { ColumnSpacing = 10, RowSpacing = 6 };
        content.Children.Add(disc);
        content.Children.Add(labels);
        bool? horizontal = null;
        ArrangeCard(featured);
        surface.SizeChanged += (_, _) => ArrangeCard(featured || surface.Width >= 158);

        void ArrangeCard(bool wide)
        {
            if (horizontal == wide) return;
            horizontal = wide;
            content.RowDefinitions.Clear();
            content.ColumnDefinitions.Clear();
            content.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            content.ColumnDefinitions.Add(new ColumnDefinition(wide ? GridLength.Auto : GridLength.Star));
            if (wide) content.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            else content.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Microsoft.Maui.Controls.Grid.SetColumn(labels, wide ? 1 : 0);
            Microsoft.Maui.Controls.Grid.SetRow(labels, wide ? 0 : 1);
            surface.MinimumHeightRequest = wide ? 116 : 151;
        }
        content.Margin = new Thickness(8, 9, 18, 9);
        content.InputTransparent = true;
        AutomationProperties.SetExcludedWithChildren(content, true);
        surface.Children.Add(content);
        var arrow = new Label
        {
            Text = "›", FontSize = 23, TextColor = KineticLogPage.Muted, InputTransparent = true,
            HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 5, 10, 0)
        };
        AutomationProperties.SetIsInAccessibleTree(arrow, false);
        surface.Children.Add(arrow);
        return new Border
        {
            BackgroundColor = Color.FromArgb(featured ? "#182634" : "#171F2B"),
            Stroke = KineticLogPage.Line, Content = surface,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }
        };
    }

    private static string? Description(string name) => name.Trim().ToLowerInvariant() switch
    {
        "home training" => "Bodyweight & bands",
        "gym training" => "Machines & free weights",
        "endurance" or "endurance training" => "Conditioning",
        "powerlifting" => "Barbell lifts",
        "outdoor training" => "Trail & outdoor",
        "cardio" => "Aerobic training",
        "mobility & rehab" => "Stretch & recovery",
        "strength" or "strength & hypertrophy" => "Strength training",
        _ => null
    };
}