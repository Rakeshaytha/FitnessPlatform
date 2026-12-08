using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class PersonalRecordsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Guid? assignmentId;
    private readonly AppSelectionField interval = new() { Title = "Show by", ItemsSource = new[] { "Month", "Day" }, SelectedIndex = 0 };
    private readonly AppSelectionField range = new() { Title = "Date range", ItemsSource = new[] { "Last 30 days", "Last 90 days", "Last 365 days" }, SelectedIndex = 1 };
    private readonly AppSelectionField activityMetric = new() { Title = "Activity metric", ItemsSource = new[] { "Training days", "Exercises completed" }, SelectedIndex = 0 };
    private readonly AppSelectionField exercise = new() { Title = "Exercise", ItemDisplayBinding = new Binding(nameof(WorkoutAnalyticsSeries.Label)) };
    private readonly AppSelectionField exerciseMetric = new() { Title = "Progress metric", ItemsSource = new[] { "Heaviest set", "Most reps in a set" }, SelectedIndex = 0 };
    private readonly VerticalStackLayout activityChart = new() { Spacing = 8 };
    private readonly VerticalStackLayout exerciseChart = new() { Spacing = 8 };
    private readonly Border activityCard;
    private readonly Border exerciseCard;
    private WorkoutAnalyticsResponse? report;
    private static readonly Color ActivityInk = Color.FromArgb("#F8FAFC");
    private static readonly Color ActivitySurface = Color.FromArgb("#151921");
    private static readonly Color ProgressInk = Color.FromArgb("#F8FAFC");
    private static readonly Color ProgressSurface = Color.FromArgb("#1F2430");

    private MemberAppSettings settings = new();

    public PersonalRecordsPage(MemberTrainingApi api, Guid? assignmentId = null, string? planName = null)
        : base("Personal records")
    {
        this.api = api;
        this.assignmentId = assignmentId;
        if (planName is not null)
            Body.Add(Text(planName));

        Body.Add(Card(WorkoutIcon.Header(Heading("Training activity"),
            WorkoutIcon.Create("↻", "Refresh personal records", LoadAsync)),
            TwoColumns(Field("Date range", range), Field("Show by", interval))));
        activityCard = Card(SectionTitle("Activity over time", ActivityInk, ActivitySurface),
            Field("Measure", activityMetric), activityChart);
        exerciseCard = Card(SectionTitle("Weight and rep progress", ProgressInk, ProgressSurface),
            Field("Exercise", exercise), Field("Measure", exerciseMetric), exerciseChart);
        AddResults();
        interval.SelectedIndexChanged += async (_, _) => await LoadAsync();
        range.SelectedIndexChanged += async (_, _) => await LoadAsync();
        activityMetric.SelectedIndexChanged += (_, _) => DrawActivity();
        exercise.SelectedIndexChanged += (_, _) => DrawExercise();
        exerciseMetric.SelectedIndexChanged += (_, _) => DrawExercise();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (report is null)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        settings = await api.ReadSettingsAsync();
        var previousExercise = (exercise.SelectedItem as WorkoutAnalyticsSeries)?.Key;
        var days = range.SelectedIndex switch { 0 => 30, 2 => 365, _ => 90 };
        var to = DateTime.Today;
        var bucket = interval.SelectedIndex == 1 ? WorkoutAnalyticsInterval.Day : WorkoutAnalyticsInterval.Month;
        var path = FormattableString.Invariant($"{MemberTrainingApi.SessionsPath}/analytics?grouping=Exercise&interval={bucket}&fromDate={to.AddDays(1 - days):yyyy-MM-dd}&toDate={to:yyyy-MM-dd}");
        if (assignmentId is Guid plan)
            path += $"&assignmentId={plan}";

        report = await api.GetAsync<WorkoutAnalyticsResponse>(path);
        Results.Children.Clear();
        var totals = report.Totals;
        Results.Add(TwoColumns(Stat("Days trained", totals.TrainingDays, ActivityInk, ActivitySurface),
            Stat("Exercises completed", totals.ExercisesPerformed, ProgressInk, ProgressSurface)));
        if (report.OverallPoints.Count == 0)
        {
            Results.Add(Card(Heading("Start building your records"), Text("Finish a workout or log an exercise to see your training progress.")));
            return;
        }

        Results.Add(activityCard);
        Results.Add(exerciseCard);
        exercise.ItemsSource = report.Series.ToList();
        exercise.SelectedItem = report.Series.FirstOrDefault(item => item.Key == previousExercise) ??
            report.Series.MaxBy(item => item.Points.LastOrDefault()?.PeriodStart);
        DrawActivity();
        DrawExercise();
    }, "Could not load personal records. Tap refresh to try again.");

    private void DrawActivity()
    {
        if (report is not null)
            Draw(activityChart, report.OverallPoints, activityMetric.SelectedIndex == 1
                ? WorkoutAnalyticsMetric.ExercisesPerformed : WorkoutAnalyticsMetric.TrainingDays, "", showBest: false);
    }

    private void DrawExercise()
    {
        if (exercise.SelectedItem is not WorkoutAnalyticsSeries selected)
            return;
        var weight = exerciseMetric.SelectedIndex == 0;
        Draw(exerciseChart, selected.Points, weight ? WorkoutAnalyticsMetric.PeakWeight : WorkoutAnalyticsMetric.PeakReps,
            weight ? $" {settings.WeightUnit}" : " reps", showBest: true);
    }

    private void Draw(VerticalStackLayout chart, IReadOnlyList<WorkoutAnalyticsPoint> points,
        WorkoutAnalyticsMetric metric, string unit, bool showBest)
    {
        chart.Children.Clear();
        var measurements = points.Where(item => item.Totals.Value(metric).HasValue).ToList();
        if (measurements.Count == 0)
        {
            chart.Add(Text("No measurements recorded for this view."));
            return;
        }

        var peak = measurements.Max(item => item.Totals.Value(metric))!.Value;
        var month = report?.Interval == WorkoutAnalyticsInterval.Month;
        var format = month ? "MMM yyyy" : "d MMM yyyy";
        var accent = showBest ? ProgressInk : ActivityInk;
        var surface = showBest ? ProgressSurface : ActivitySurface;
        var plot = new WorkoutAnalyticsPlot(measurements, metric, Math.Max(1, peak), month ? "MMM yy" : "d MMM",
            accent, showBest ? Color.FromArgb("#287292") : null, value => settings.FormatMetric(value, metric));
        var graph = new GraphicsView { Drawable = plot, HeightRequest = 156, MinimumWidthRequest = plot.MinimumWidth };
        SemanticProperties.SetDescription(graph, "Progress chart. Choose a recorded period to read its exact value.");
        var dates = new AppSelectionField
        {
            Title = "Recorded period",
            ItemsSource = measurements.Select(item => $"{item.PeriodStart.ToString(format)} · {settings.DisplayMetric(item.Totals.Value(metric)!.Value, metric):#,0.##}{unit}").ToList(),
            SelectedIndex = measurements.Count - 1
        };
        var periodLabel = new Label { TextColor = accent, FontSize = 12 };
        var periodValue = new Label { TextColor = accent, FontSize = 26, FontAttributes = FontAttributes.Bold };
        var readout = Card(periodLabel, periodValue);
        readout.BackgroundColor = surface;
        readout.StrokeThickness = 0;
        void ShowPeriod(int index)
        {
            var point = measurements[index];
            periodLabel.Text = point.PeriodStart.ToString(format);
            periodValue.Text = $"{settings.DisplayMetric(point.Totals.Value(metric)!.Value, metric):#,0.##}{unit}";
        }

        ShowPeriod(dates.SelectedIndex);
        if (showBest)
        {
            var best = SectionTitle($"Best · {settings.DisplayMetric(peak, metric):#,0.##}{unit}", accent, surface);
            chart.Add(TwoColumns(readout, best));
        }
        else
            chart.Add(readout);

        var scroll = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = graph, HeightRequest = 165 };
        dates.SelectedIndexChanged += async (_, _) =>
        {
            if (dates.SelectedIndex < 0)
                return;
            ShowPeriod(dates.SelectedIndex);
            plot.SelectedIndex = dates.SelectedIndex;
            graph.Invalidate();
            var fraction = (double)dates.SelectedIndex / Math.Max(1, measurements.Count - 1);
            await scroll.ScrollToAsync(Math.Max(0, graph.Width - scroll.Width) * fraction, 0, true);
        };
        var plotSurface = Card(scroll);
        plotSurface.BackgroundColor = Color.FromArgb("#0B0D10");
        plotSurface.Padding = new Thickness(2, 6);
        plotSurface.StrokeThickness = 0;
        chart.Add(plotSurface);
        chart.Add(Field("Recorded period", dates));
    }

    private static Border SectionTitle(string caption, Color ink, Color surface)
    {
        var label = Heading(caption, 18);
        label.TextColor = ink;
        var title = Card(label);
        title.BackgroundColor = surface;
        title.StrokeThickness = 0;
        title.Padding = new Thickness(12, 9);
        return title;
    }

    private static View Field(string caption, View control) =>
        new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = caption, FontSize = 12, FontAttributes = FontAttributes.Bold }, control }
        };

    private static View Stat(string caption, int value, Color ink, Color surface)
    {
        var card = Card(new Label { Text = caption, TextColor = ink },
            new Label { Text = value.ToString("N0"), FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = ink });
        card.BackgroundColor = surface;
        card.StrokeThickness = 0;
        return card;
    }

    private static Grid TwoColumns(View first, View second)
    {
        var grid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        grid.Add(first, 0);
        grid.Add(second, 1);
        return grid;
    }
}
