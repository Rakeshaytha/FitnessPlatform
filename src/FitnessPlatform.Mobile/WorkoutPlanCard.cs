namespace FitnessPlatform.Mobile;

internal static class WorkoutPlanCard
{
    internal static Border Create(string title, string? photo, int days, int weeks, string? location,
        IReadOnlyList<string> tags, string actionLabel, Func<Task> open, string? status = null,
        DateOnly? startDate = null, int completedDays = 0)
    {
        var cover = new Border
        {
            WidthRequest = 62, HeightRequest = 62, StrokeThickness = 0,
            BackgroundColor = KineticLogPage.Raised,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = MemberPhotoPicker.PhotoSource(photo) is { } source
                ? new Image { Source = source, Aspect = Aspect.AspectFill }
                : new Image { Source = WorkoutIcon.Image("▤"), WidthRequest = 22, HeightRequest = 22,
                    HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
        };
        AutomationProperties.SetExcludedWithChildren(cover, true);
        var name = MemberContentPage.Heading(title, 17);
        name.VerticalOptions = LayoutOptions.Center;
        var header = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
        };
        header.Add(cover, 0);
        header.Add(name, 1);
        var active = string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(status))
        {
            header.Add(new Border
            {
                BackgroundColor = active ? KineticLogPage.Cyan : KineticLogPage.Raised,
                StrokeThickness = 0, Padding = new Thickness(7, 4), VerticalOptions = LayoutOptions.Center,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                Content = new Label { Text = status.ToUpperInvariant(), FontSize = 10, FontAttributes = FontAttributes.Bold,
                    TextColor = active ? KineticLogPage.Canvas : KineticLogPage.Muted }
            }, 2);
        }

        var body = new VerticalStackLayout { Spacing = 10, Children = { header } };
        if (days > 0 || weeks > 0 || !string.IsNullOrWhiteSpace(location))
            body.Add(FilledControl.Columns(
                Metric("Frequency", days > 0 ? $"{days} {(days == 1 ? "DAY" : "DAYS")}/WK" : "—", KineticLogPage.Lime),
                Metric("Duration", weeks > 0 ? $"{weeks} {(weeks == 1 ? "WEEK" : "WEEKS")}" : "—", KineticLogPage.Lime),
                Metric("Location", string.IsNullOrWhiteSpace(location) ? "—" : location.ToUpperInvariant(), KineticLogPage.Cyan)));

        if (active && startDate is DateOnly start && weeks > 0 && days > 0)
            body.Add(Progress(start, weeks, days, completedDays));
        else if (startDate is DateOnly savedStart)
            body.Add(new Label { Text = $"Starts {savedStart:d MMM yyyy}", FontSize = 12, TextColor = KineticLogPage.Muted });

        var action = AppControls.Action(actionLabel, open);
        action.FontSize = 13;
        action.CornerRadius = 22;
        action.MinimumHeightRequest = 44;
        action.Padding = new Thickness(10, 5);
        action.ImageSource = new FontImageSource { Glyph = "→", Color = KineticLogPage.Canvas, Size = 16 };
        action.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 5);
        SemanticProperties.SetDescription(action, $"{actionLabel} {title}");
        var footer = new Grid
        {
            ColumnSpacing = 8, ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }
        };
        if (tags.Count > 0)
        {
            var chips = FilterControls.ChipRow();
            FilterControls.ShowChips(chips, tags.ToArray());
            footer.Add(new VerticalStackLayout { Spacing = 4, Children =
                { new Label { Text = "Focus & equipment", FontSize = 12, TextColor = KineticLogPage.Muted }, chips } }, 0);
        }
        action.VerticalOptions = LayoutOptions.End;
        footer.Add(action, 1);
        body.Add(footer);
        return MemberContentPage.Card(body);
    }

    private static View Metric(string label, string value, Color color)
    {
        var tile = MemberContentPage.Card(
            new Label { Text = value, FontSize = 12, FontAttributes = FontAttributes.Bold,
                TextColor = color, HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = label, FontSize = 11, TextColor = KineticLogPage.Muted,
                HorizontalTextAlignment = TextAlignment.Center });
        tile.Padding = new Thickness(4, 7);
        tile.BackgroundColor = KineticLogPage.Raised;
        return tile;
    }

    private static View Progress(DateOnly start, int weeks, int days, int completedDays)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var target = (long)weeks * days;
        var completed = Math.Clamp(completedDays, 0L, target);
        var fraction = (double)completed / target;
        var segmentCount = Math.Min(weeks, 12);
        var track = new Grid { ColumnSpacing = 4 };
        for (var index = 0; index < segmentCount; index++)
        {
            var fill = Math.Clamp(fraction * segmentCount - index, 0, 1);
            track.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var background = new BoxView { HeightRequest = 5, CornerRadius = 3,
                Color = fill >= 1 ? KineticLogPage.Lime : KineticLogPage.Raised };
            if (fill is > 0 and < 1)
            {
                var partial = new Grid
                {
                    ColumnDefinitions = { new(new GridLength(fill, GridUnitType.Star)),
                        new(new GridLength(1 - fill, GridUnitType.Star)) }
                };
                partial.Add(background);
                Grid.SetColumnSpan(background, 2);
                partial.Add(new BoxView { HeightRequest = 5, CornerRadius = 3, Color = KineticLogPage.Lime });
                track.Add(partial, index);
            }
            else track.Add(background, index);
        }
        AutomationProperties.SetExcludedWithChildren(track, true);
        var week = Math.Clamp((today.DayNumber - start.DayNumber) / 7 + 1, 1, weeks);
        var date = today < start ? $"Starts {start:d MMM}" : $"Week {week} of {weeks}";
        var summary = new Label { Text = $"{date} · {fraction:P0} of training-day target",
            FontSize = 12, TextColor = KineticLogPage.Muted };
        return new VerticalStackLayout { Spacing = 5, Children = { summary, track } };
    }
}
