using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutAnalyticsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly DatePicker from = new() { Date = DateTime.Today.AddDays(-83) };
    private readonly DatePicker to = new() { Date = DateTime.Today };
    private WorkoutAnalyticsGrouping grouping;
    private readonly Dictionary<WorkoutAnalyticsGrouping, Button> groupButtons = new();
    private readonly Picker interval = new() { Title = "Interval" };
    private readonly Picker metric = new() { Title = "Metric" };
    private readonly Picker series = new() { Title = "Series", ItemDisplayBinding = new Binding(nameof(WorkoutAnalyticsSeries.Label)) };
    private readonly VerticalStackLayout chart = new() { Spacing = 8 };
    private readonly Border progressCard;
    private WorkoutAnalyticsResponse? report;
    private static readonly Color Ink = Color.FromArgb("#16304B");
    private static readonly Color BlueFill = Color.FromArgb("#EDF5FC");
    private static readonly Color GreenFill = Color.FromArgb("#EAF6F2");
    private static readonly Color Stroke = Color.FromArgb("#C8DAEA");

    private MemberAppSettings settings = new();

    public WorkoutAnalyticsPage(MemberTrainingApi api) : base("Workout analytics")
    {
        this.api = api;
        interval.ItemsSource = Enum.GetNames<WorkoutAnalyticsInterval>();
        interval.SelectedIndex = 1;
        metric.ItemsSource = new[] { "Workouts", "Working sets", "Reps", "Training volume", "Heaviest set", "Recorded exercise time (sec)", "Training days", "Exercises completed", "Most reps in a set" };
        metric.SelectedIndex = 3;
        metric.SelectedIndexChanged += (_, _) => DrawChart();
        series.SelectedIndexChanged += (_, _) => DrawChart();
        Body.Add(Card(Heading("View by"), GroupSelector()));
        Body.Add(Card(TwoColumns(Field("From date", from), Field("To date", to)),
            Field("Interval", interval), Action("Apply filters", LoadAsync)));
        progressCard = Card(Heading("Progress over time"), Field("Series", series), Field("Metric", metric), chart);
        AddResults();
    }

    private ScrollView GroupSelector()
    {
        var row = new HorizontalStackLayout { Spacing = 6 };
        foreach (var (value, label) in new[]
        {
            (WorkoutAnalyticsGrouping.Overall, "Overall"), (WorkoutAnalyticsGrouping.Plan, "Workout plan"),
            (WorkoutAnalyticsGrouping.Exercise, "Exercise"), (WorkoutAnalyticsGrouping.BodyPart, "Body part"),
            (WorkoutAnalyticsGrouping.MuscleGroup, "Muscle group"), (WorkoutAnalyticsGrouping.Weekday, "Day of week"),
            (WorkoutAnalyticsGrouping.Equipment, "Equipment"), (WorkoutAnalyticsGrouping.Source, "Logging source")
        })
        {
            var chip = Action(label, async () =>
            {
                if (grouping == value)
                    return;
                grouping = value;
                HighlightGroup();
                await LoadAsync();
            });
            chip.Padding = new Thickness(12, 6);
            chip.CornerRadius = 16;
            chip.MinimumHeightRequest = 44;
            groupButtons.Add(value, chip);
            row.Add(chip);
        }
        HighlightGroup();
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row, HeightRequest = 48 };
    }

    private void HighlightGroup()
    {
        foreach (var (value, chip) in groupButtons)
        {
            var selected = value == grouping;
            chip.BackgroundColor = selected ? Color.FromArgb("#185784") : BlueFill;
            chip.TextColor = selected ? Colors.White : Ink;
            SemanticProperties.SetDescription(chip, selected ? $"{chip.Text}, selected" : chip.Text);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (report is null)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        settings = await api.ReadSettingsAsync();
        report = null;
        Results.Children.Clear();
        if (from.Date is not DateTime start || to.Date is not DateTime end || end < start || (end.Date - start.Date).TotalDays > 365)
        {
            Results.Add(Text("Choose a date range of up to 366 days."));
            return;
        }

        var bucket = (WorkoutAnalyticsInterval)interval.SelectedIndex;
        var path = FormattableString.Invariant(
            $"{MemberTrainingApi.SessionsPath}/analytics?fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}&grouping={grouping}&interval={bucket}");
        report = await api.GetAsync<WorkoutAnalyticsResponse>(path);
        if (report.Series.Count == 0)
        {
            Results.Add(Text("No completed working sets in this date range."));
            ShowPlanAdherence();
            return;
        }

        var totals = report.Totals;
        Results.Add(TwoColumns(MetricCard("Training days", totals.TrainingDays.ToString("N0"), BlueFill),
            MetricCard("Workouts", totals.Workouts.ToString("N0"), GreenFill)));
        Results.Add(TwoColumns(MetricCard("Reps", Format(totals, WorkoutAnalyticsMetric.Reps), GreenFill),
            MetricCard("Training volume", Format(totals, WorkoutAnalyticsMetric.Volume), BlueFill)));
        Results.Add(MetricCard("Working sets", totals.Sets.ToString("N0"), BlueFill));
        Results.Add(progressCard);
        series.ItemsSource = report.Series.ToList();
        series.SelectedIndex = 0;
        DrawChart();
        ShowPlanAdherence();
    }, "Could not load analytics. Check your profile and try again.");

    private void ShowPlanAdherence()
    {
        if (report is null || report.PlanAdherence.Count == 0)
            return;

        Results.Add(Heading("Plan follow-through"));
        Results.Add(Text("Weekly targets count full plan weeks that have ended. Each day counts once toward its week."));
        foreach (var plan in report.PlanAdherence)
        {
            var rows = new List<View>
            {
                Heading(plan.PlanName), Text($"Started {plan.StartDate:d MMM yyyy} · {plan.DaysPerWeek} target days/week")
            };
            if (plan.CurrentWeekTarget is int weeklyTarget)
            {
                var label = $"{plan.CurrentWeekCompleted} of {weeklyTarget} planned workouts complete this plan week";
                rows.Add(Heading(label));
                var currentWeek = new ProgressBar { Progress = Math.Min(1d, (double)plan.CurrentWeekCompleted / weeklyTarget) };
                SemanticProperties.SetDescription(currentWeek, label);
                rows.Add(currentWeek);
            }
            if (plan.TargetPercent is int percent)
            {
                rows.Add(Heading($"{percent}% of target"));
                var progress = new ProgressBar { Progress = (double)plan.CreditedDays / plan.TargetDays };
                SemanticProperties.SetDescription(progress, $"{plan.CreditedDays} of {plan.TargetDays} target days met");
                rows.Add(progress);
                rows.Add(Text($"{plan.CreditedDays} of {plan.TargetDays} target days met"));
            }
            else
                rows.Add(Text("Progress toward the weekly target appears after a full plan week ends."));

            rows.Add(Text($"{plan.LoggedTrainingDays} training days logged in this range"));
            if (plan.PlannedExercises > 0)
                rows.Add(Text($"{plan.CompletedExercises} of {plan.PlannedExercises} exercises completed in finished workouts"));
            Results.Add(Card(rows.ToArray()));
        }
    }

    private void DrawChart()
    {
        chart.Children.Clear();
        if (report is null || series.SelectedItem is not WorkoutAnalyticsSeries selected || metric.SelectedIndex < 0)
            return;

        var measure = (WorkoutAnalyticsMetric)metric.SelectedIndex;
        var values = selected.Points.Where(point => point.Totals.Value(measure).HasValue).ToList();
        if (values.Count == 0)
            chart.Add(Text("No measurements recorded for this metric."));
        else
        {
            var scale = Math.Max(1m, values.Max(point => point.Totals.Value(measure)!.Value));
            var peak = values.MaxBy(point => point.Totals.Value(measure))!;
            var period = new Picker
            {
                Title = "Recorded period",
                ItemsSource = values.Select(point => $"{point.PeriodStart:d MMM yyyy} · {Format(point.Totals, measure)}").ToList(),
                SelectedIndex = values.Count - 1
            };
            var plot = new WorkoutAnalyticsPlot(values, measure, scale, axisValue: value => settings.DisplayMetric(value, measure));
            var graph = new GraphicsView { Drawable = plot, HeightRequest = 200, MinimumWidthRequest = plot.MinimumWidth };
            SemanticProperties.SetDescription(graph, "Training progress. Use the recorded period selector to read each value.");
            period.SelectedIndexChanged += (_, _) =>
            {
                if (period.SelectedIndex < 0)
                    return;
                plot.SelectedIndex = period.SelectedIndex;
                graph.Invalidate();
            };
            chart.Add(TwoColumns(MetricCard("Latest period", Format(values[^1].Totals, measure), BlueFill),
                MetricCard("Highest period", Format(peak.Totals, measure), GreenFill)));
            chart.Add(new ScrollView { Content = graph, Orientation = ScrollOrientation.Horizontal, HeightRequest = 216 });
            chart.Add(Field("Recorded period", period));
        }

        if (report.Series.Count > 1)
        {
            chart.Add(Heading("Compare groups"));
            var max = Math.Max(1m, report.Series.Max(item => item.Totals.Value(measure) ?? 0));
            foreach (var group in report.Series.OrderByDescending(item => item.Totals.Value(measure)))
            {
                var selectedGroup = group.Key == selected.Key;
                var row = Action($"{group.Label} · {Format(group.Totals, measure)}", () =>
                {
                    series.SelectedItem = group;
                    return Task.CompletedTask;
                });
                row.BackgroundColor = selectedGroup ? Color.FromArgb("#DCEAF7") : BlueFill;
                row.TextColor = Ink;
                var bar = new ProgressBar
                {
                    Progress = (double)((group.Totals.Value(measure) ?? 0) / max),
                    ProgressColor = Color.FromArgb("#286B9C")
                };
                chart.Add(new VerticalStackLayout { Spacing = 2, Children = { row, bar } });
            }
        }
    }

    private static View Field(string caption, View control) =>
        new VerticalStackLayout { Spacing = 4, Children = { Text(caption), control } };

    private static Grid TwoColumns(View left, View right)
    {
        var grid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        grid.Add(left, 0);
        grid.Add(right, 1);
        return grid;
    }

    private static View MetricCard(string caption, string value, Color fill)
    {
        var title = new Label { Text = caption, TextColor = Ink, FontSize = 13 };
        var number = new Label { Text = value, TextColor = Ink, FontSize = 22, FontAttributes = FontAttributes.Bold };
        return new Border
        {
            BackgroundColor = fill,
            Stroke = Stroke,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Padding = 12,
            Content = new VerticalStackLayout { Spacing = 4, Children = { title, number } }
        };
    }

    private string Format(WorkoutAnalyticsTotals totals, WorkoutAnalyticsMetric measure) =>
        totals.Value(measure) is decimal value
            ? $"{settings.DisplayMetric(value, measure):#,0.##}{(measure is WorkoutAnalyticsMetric.Volume or WorkoutAnalyticsMetric.PeakWeight ? $" {settings.WeightUnit}" : measure == WorkoutAnalyticsMetric.ExerciseTime ? " sec" : "")}"
            : "—";
}
