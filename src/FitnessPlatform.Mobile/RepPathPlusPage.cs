namespace FitnessPlatform.Mobile;

internal sealed class RepPathPlusPage : MemberContentPage
{
    private static readonly Color Lime = KineticLogPage.Lime;
    private static readonly Color Muted = Color.FromArgb("#B1BCCB");

    public RepPathPlusPage() : base("RepPath Plus")
    {
        Body.Clear();
        Body.Padding = new Thickness(16, 14, 16, 24);

        var info = new ToolbarItem { Text = "About the preview", IconImageSource = WorkoutIcon.Image("ⓘ") };
        info.Clicked += async (_, _) => await AppControls.ShowNoticeAsync(this, "Membership preview",
            "Preview planned Plus features and compare membership options. Your current access stays the same during the preview.");
        var share = new ToolbarItem { Text = "Share RepPath Plus", IconImageSource = WorkoutIcon.Image("↗") };
        share.Clicked += async (_, _) => await Share.Default.RequestAsync(new ShareTextRequest
        {
            Title = "RepPath Plus", Text = "Explore RepPath Plus in RepPath under Settings."
        });
        ToolbarItems.Add(info);
        ToolbarItems.Add(share);

        var title = Heading("RepPath Plus ✦", 35);
        title.TextColor = KineticLogPage.Ink;
        var benefits = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var label in new[] { "Full library", "Deeper insights", "Ad-free", "Custom timers" })
        {
            var benefit = Tag("✦  " + label, Color.FromArgb("#253942"), KineticLogPage.Ink);
            benefit.Margin = new Thickness(0, 3, 5, 0);
            benefits.Add(benefit);
        }

        var hero = Card(Tag("★  MEMBERSHIP PREVIEW", Color.FromArgb("#31482B"), Lime), title,
            Detail("Full exercise library, deeper progress insights, and an ad-free experience."), benefits);
        hero.Padding = new Thickness(16, 15);
        hero.StrokeThickness = 2;
        hero.Stroke = new SolidColorBrush(Color.FromArgb("#9CCB4B"));
        hero.Background = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb("#152F2D"), 0), new(Color.FromArgb("#314722"), .65f), new(Color.FromArgb("#192432"), 1)
        }, new Point(0, 0), new Point(1, 1));
        hero.Shadow = new Shadow { Brush = new SolidColorBrush(Color.FromArgb("#7BAA32")), Radius = 14, Opacity = .42f };
        Body.Add(hero);

        (string Name, string Free, string Plus, PlusFeatureDemo.Feature? Demo)[] features =
        [
            ("Workout plans", "Included", "Included", null),
            ("Workout logging", "Included", "Included", null),
            ("Timers & haptics", "Included", "Included", null),
            ("Custom workout timers", "Defaults", "Custom controls", PlusFeatureDemo.Feature.Timers),
            ("Workout reminders", "—", "Included", PlusFeatureDemo.Feature.Reminders),
            ("Exercise library", "Starter", "Full library", PlusFeatureDemo.Feature.Library),
            ("Workout data export", "—", "Planned", PlusFeatureDemo.Feature.Export),
            ("Offline exercise guides", "—", "Included", PlusFeatureDemo.Feature.Offline),
            ("Analytics", "Activity totals", "Trends & records", PlusFeatureDemo.Feature.Analytics),
            ("Plan comparisons", "—", "Included", PlusFeatureDemo.Feature.Plans),
            ("AI Features", "—", "Planned", PlusFeatureDemo.Feature.Ai),
            ("Smart Connect", "—", "Planned", PlusFeatureDemo.Feature.Connect),
            ("Ads at launch", "Ad-free", "Ad-free", null)
        ];

        var differences = new Switch { OnColor = Lime };
        SemanticProperties.SetDescription(differences, "Show only differences");
        var table = new VerticalStackLayout { Spacing = 0 };
        table.Add(ComparisonRow("Feature", "Free", "PLUS", header: true));
        var rows = features.Select(feature => ComparisonRow(feature.Name, feature.Free, feature.Plus, demo: feature.Demo)).ToArray();
        foreach (var row in rows) table.Add(row);
        var expanded = false;
        var more = new Button();
        AppControls.StyleButton(more, "More features", primary: false);
        more.Clicked += (_, _) =>
        {
            expanded = !expanded;
            UpdateTable();
        };
        more.HorizontalOptions = LayoutOptions.Start;
        differences.Toggled += (_, _) => UpdateTable();
        UpdateTable();
        Body.Add(Panel(WorkoutIcon.Header(Heading("Compare plans", 22), Detail("Differences"), differences), table, more));

        var roadmap = new HorizontalStackLayout { Spacing = 8 };
        roadmap.Add(UpcomingFeature("◎", "Personalized plans", "Training tailored to your goals, equipment, and schedule.", "#64DDB3"));
        roadmap.Add(UpcomingFeature("✧", "AI Features", "Workout recaps and performance insights with your consent.", "#D8A9FC",
            () => PlusFeatureDemo.ShowAsync(this, "AI Features", PlusFeatureDemo.Feature.Ai, planned: true)));
        roadmap.Add(UpcomingFeature("↔", "Smart Connect", "Import cardio from supported wearables and health apps.", "#6AD7F6",
            () => PlusFeatureDemo.ShowAsync(this, "Smart Connect", PlusFeatureDemo.Feature.Connect, planned: true)));
        roadmap.Add(UpcomingFeature("↗", "Freelance coaches", "Find independent trainers and nutritionists.", "#BECBE0"));
        roadmap.Add(UpcomingFeature("◷", "Subscription options", "Weekly and annual billing planned.", "#F0CB83"));
        Body.Add(WorkoutIcon.Header(Heading("Upcoming in Plus", 22), Tag("ROADMAP", Color.FromArgb("#232C3A"), Muted)));
        Body.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = roadmap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never });

        void UpdateTable()
        {
            for (var i = 0; i < rows.Length; i++)
                rows[i].IsVisible = differences.IsToggled ? features[i].Free != features[i].Plus : expanded || i < 7;
            more.IsVisible = !differences.IsToggled;
            more.Text = expanded ? "Fewer features" : "More features";
        }
    }

    private static Border UpcomingFeature(string glyph, string title, string description, string color, Func<Task>? demo = null)
    {
        var accent = Color.FromArgb(color);
        var mark = new Label { Text = glyph, TextColor = accent, FontSize = 20, HorizontalTextAlignment = TextAlignment.Center };
        var badge = Tag(mark, accent.WithAlpha(.15f));
        AutomationProperties.SetExcludedWithChildren(badge, true);
        var caption = Detail(description);
        caption.FontSize = 12;
        var card = Panel(badge, Heading(title, 15), caption);
        card.WidthRequest = 143;
        card.MinimumHeightRequest = 146;
        if (demo is not null)
        {
            var watch = AppControls.Action("Watch demo", demo, primary: false);
            watch.FontSize = 11;
            watch.Padding = 0;
            if (card.Content is VerticalStackLayout stack) stack.Add(watch);
            SemanticProperties.SetDescription(watch, $"Watch the {title} demo");
        }
        return card;
    }

    private static Border Panel(params View[] items)
    {
        var card = Card(items);
        card.BackgroundColor = KineticLogPage.Surface;
        card.Stroke = KineticLogPage.Line;
        card.Padding = 11;
        return card;
    }

    private static Border Tag(string text, Color fill, Color ink) =>
        Tag(new Label { Text = text, TextColor = ink, FontSize = 11, FontAttributes = FontAttributes.Bold }, fill);

    private static Border Tag(View content, Color fill) => new()
    {
        BackgroundColor = fill, StrokeThickness = 0, HorizontalOptions = LayoutOptions.Start,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        Padding = new Thickness(8, 5), Content = content
    };
    private View ComparisonRow(string feature, string free, string plus, bool header = false, PlusFeatureDemo.Feature? demo = null)
    {
        var row = new Grid
        {
            ColumnSpacing = 5,
            Padding = new Thickness(5, 3), MinimumHeightRequest = 39,
            ColumnDefinitions = { new(new GridLength(4, GridUnitType.Star)),
                new(new GridLength(2, GridUnitType.Star)), new(new GridLength(4, GridUnitType.Star)), new(44) }
        };
        row.Add(Cell(feature, header ? Muted : KineticLogPage.Ink, header), 0);
        row.Add(Cell(free, header ? KineticLogPage.Ink : Muted, header), 1);
        if (header) row.BackgroundColor = Color.FromArgb("#202834");
        var state = header ? plus : plus == "Planned" ? $"✦  {plus}" : $"✓  {plus}";
        row.Add(Cell(state, plus == "Planned" ? Color.FromArgb("#F2CA73") : Lime, header), 2);
        if (demo is { } featureDemo)
        {
            var info = AppControls.Action("ⓘ", () => PlusFeatureDemo.ShowAsync(this, feature, featureDemo, plus == "Planned"), primary: false);
            info.Padding = 0;
            info.MinimumWidthRequest = 44;
            info.MinimumHeightRequest = 44;
            info.VerticalOptions = LayoutOptions.Center;
            info.FontSize = 19;
            info.TextColor = Muted;
            info.BackgroundColor = Colors.Transparent;
            info.BorderWidth = 0;
            SemanticProperties.SetDescription(info, $"Watch a demo of {feature}");
            row.Add(info, 3);
        }

        var divider = new BoxView { HeightRequest = 1, Color = Color.FromArgb("#303848") };
        return new VerticalStackLayout { Children = { row, divider } };
    }

    private static Label Detail(string text) =>
        new() { Text = text, FontSize = 14, TextColor = Muted, LineHeight = 1.2 };

    private static Label Cell(string text, Color color, bool bold) =>
        new() { Text = text, TextColor = color, FontSize = 13,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            VerticalOptions = LayoutOptions.Center };

    internal static Button LockedButton(INavigation navigation, string feature, string label = "Plus  ›")
    {
        var button = AppControls.Action(label, () => navigation.PushAsync(new RepPathPlusPage()), primary: false);
        button.TextColor = KineticLogPage.Muted;
        SemanticProperties.SetDescription(button, $"Explore Plus for {feature}");
        return button;
    }

    internal static Button OpenButton(INavigation navigation) =>
        AppControls.Action("Explore RepPath Plus", () => navigation.PushAsync(new RepPathPlusPage()), primary: false);
}
