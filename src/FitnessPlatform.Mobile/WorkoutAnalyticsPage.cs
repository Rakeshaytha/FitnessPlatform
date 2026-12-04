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
    private readonly VerticalStackLayout overview = new() { Spacing = 10 };
    private WorkoutAnalyticsResponse? report;
    private static readonly Color Ink = Color.FromArgb("#F8FAFC");
    private static readonly Color PeachFill = Color.FromArgb("#151921");
    private static readonly Color SandFill = Color.FromArgb("#1F2430");
    private static readonly Color Stroke = Color.FromArgb("#303848");

    private MemberAppSettings settings = new();
    private readonly SegmentedPills periods;

    public WorkoutAnalyticsPage(MemberTrainingApi api) : base("Personal Milestones")
    {
        this.api = api;
        interval.ItemsSource = Enum.GetNames<WorkoutAnalyticsInterval>();
        interval.SelectedIndex = 1;
        metric.ItemsSource = new[] { "Workouts", "Working sets", "Reps", "Training volume", "Heaviest set", "Recorded exercise time", "Training days", "Exercises completed", "Most reps in a set", "Cardio time" };
        metric.SelectedIndex = 3;
        metric.SelectedIndexChanged += (_, _) => DrawChart();
        series.SelectedIndexChanged += (_, _) => DrawChart();
        var ranges = new[] { 7, 30, 365 };
        periods = new SegmentedPills(["Week", "Month", "Year"], async index =>
        {
            periods!.Select(index);
            await SetRangeAsync(ranges[index]);
        });
        void SyncPeriod()
        {
            var today = DateTime.Today;
            periods.Select(to.Date == today && from.Date is DateTime start
                ? Array.IndexOf(ranges, (today - start.Date).Days + 1) : -1);
        }
        from.DateSelected += (_, _) => SyncPeriod();
        to.DateSelected += (_, _) => SyncPeriod();
        Body.Children.RemoveAt(0);
        Body.Add(periods);
        Body.Add(overview);
        var filters = new VerticalStackLayout
        {
            Spacing = 8, IsVisible = false,
            Children = { Heading("View by"), GroupSelector(), TwoColumns(Field("From date", from), Field("To date", to)),
                Field("Interval", interval), Action("Apply filters", LoadAsync) }
        };
        Body.Add(Card(WorkoutIcon.Header(Heading("Filters and grouping"),
            WorkoutIcon.Create("≡", "Show or hide analytics filters", () =>
            {
                filters.IsVisible = !filters.IsVisible;
                return Task.CompletedTask;
            })), filters));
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
            chip.BackgroundColor = selected ? Color.FromArgb("#C6F432") : PeachFill;
            chip.TextColor = selected ? KineticLogPage.Canvas : Ink;
            SemanticProperties.SetDescription(chip, selected ? $"{chip.Text}, selected" : chip.Text);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (report is null)
            await LoadAsync();
    }

    private Task SetRangeAsync(int days)
    {
        to.Date = DateTime.Today;
        from.Date = DateTime.Today.AddDays(1 - days);
        interval.SelectedIndex = days switch { 7 => 0, 30 => 1, _ => 2 };
        return LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        settings = await api.ReadSettingsAsync();
        report = null;
        Results.Children.Clear();
        overview.Children.Clear();
        if (from.Date is not DateTime start || to.Date is not DateTime end || end < start || (end.Date - start.Date).TotalDays > 365)
        {
            Results.Add(Text("Choose a date range of up to 366 days."));
            return;
        }

        var bucket = (WorkoutAnalyticsInterval)interval.SelectedIndex;
        var path = FormattableString.Invariant(
            $"{MemberTrainingApi.SessionsPath}/analytics?fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}&grouping={grouping}&interval={bucket}&timeZoneId={Uri.EscapeDataString(TimeZoneInfo.Local.Id)}");
        report = await api.GetAsync<WorkoutAnalyticsResponse>(path);
        overview.Add(ActivityCard(report));
        if (report.Series.Count == 0)
        {
            Results.Add(Text("No completed working sets in this date range."));
            ShowPlanAdherence();
            return;
        }

        var totals = report.Totals;
        Results.Add(TwoColumns(MetricCard("Workouts", totals.Workouts.ToString("N0"), SandFill, "◷"),
            MetricCard("Exercises completed", totals.ExercisesPerformed.ToString("N0"), PeachFill, "✓")));
        Results.Add(TwoColumns(MetricCard("Reps", Format(totals, WorkoutAnalyticsMetric.Reps), SandFill, "↻"),
            MetricCard("Training volume", Format(totals, WorkoutAnalyticsMetric.Volume), PeachFill, "◆")));
        Results.Add(MetricCard("Working sets", totals.Sets.ToString("N0"), PeachFill, "▤"));
        Results.Add(progressCard);
        series.ItemsSource = report.Series.ToList();
        series.SelectedIndex = 0;
        DrawChart();
        ShowPlanAdherence();
    }, "Could not load analytics. Check your profile and try again.");

    private static Border ActivityCard(WorkoutAnalyticsResponse result)
    {
        var heading = Heading($"{result.Totals.TrainingDays:N0} training days", 28);
        heading.TextColor = Colors.White;
        var dates = Text($"{result.FromDate:d MMM yyyy} – {result.ToDate:d MMM yyyy}");
        dates.TextColor = Color.FromArgb("#A3AEC0");
        var content = new VerticalStackLayout { Spacing = 8, Children = { heading, dates } };

        if (result.Interval == WorkoutAnalyticsInterval.Day && result.ToDate.DayNumber - result.FromDate.DayNumber is >= 0 and < 7)
        {
            var activity = result.OverallPoints.Where(point => point.Totals.TrainingDays > 0)
                .Select(point => point.PeriodStart).ToHashSet();
            var row = new Grid { ColumnSpacing = 5 };
            for (var number = result.FromDate.DayNumber; number <= result.ToDate.DayNumber; number++)
            {
                var date = DateOnly.FromDayNumber(number);
                var logged = activity.Contains(date);
                var day = new Label { Text = date.ToString("ddd"), FontSize = 11, HorizontalTextAlignment = TextAlignment.Center,
                    TextColor = logged ? Color.FromArgb("#0B0D10") : Colors.White,
                    BackgroundColor = logged ? Color.FromArgb("#C6F432") : Color.FromArgb("#1F2430"), Padding = new Thickness(0, 7) };
                SemanticProperties.SetDescription(day, $"{date:d MMM yyyy}, {(logged ? "workout logged" : "no workout logged")}");
                row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                row.Add(day, number - result.FromDate.DayNumber);
            }
            content.Add(row);
        }

        var card = Card(content);
        card.BackgroundColor = Color.FromArgb("#151921");
        return card;
    }

    private void ShowPlanAdherence()
    {
        if (report is null || report.PlanAdherence.Count == 0)
            return;

        Results.Add(Heading("Plan follow-through"));
        Results.Add(Text("Each day with a completed plan workout counts once toward its weekly goal."));
        foreach (var plan in report.PlanAdherence)
        {
            var rows = new List<View>
            {
                Heading(plan.PlanName), Text($"Started {plan.StartDate:d MMM yyyy} · {plan.DaysPerWeek} target days/week")
            };
            if (plan.CurrentWeekTarget is int weeklyTarget)
            {
                var label = $"This plan week · {plan.CurrentWeekCompleted} of {weeklyTarget} training days";
                rows.Add(Heading(label));
                var currentWeek = new ProgressBar { ProgressColor = KineticLogPage.Lime, Progress = Math.Min(1d, (double)plan.CurrentWeekCompleted / weeklyTarget) };
                SemanticProperties.SetDescription(currentWeek, label);
                rows.Add(currentWeek);
            }
            if (plan.TargetPercent is int percent)
            {
                rows.Add(Heading($"Completed plan weeks · {percent}% of target"));
                var progress = new ProgressBar { ProgressColor = KineticLogPage.Lime, Progress = (double)plan.CreditedDays / plan.TargetDays };
                SemanticProperties.SetDescription(progress, $"{plan.CreditedDays} of {plan.TargetDays} target days met");
                rows.Add(progress);
                rows.Add(Text($"{plan.CreditedDays} of {plan.TargetDays} target days met"));
            }
            else
                rows.Add(Text("No full plan weeks have ended within the selected dates."));

            rows.Add(Text($"Selected dates · {plan.LoggedTrainingDays} training days logged"));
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
            var plot = new WorkoutAnalyticsPlot(values, measure, scale, selectedColor: KineticLogPage.Cyan, barColor: KineticLogPage.Cyan, axisLabel: value => settings.FormatMetric(value, measure));
            var graph = new GraphicsView { Drawable = plot, HeightRequest = 200, MinimumWidthRequest = plot.MinimumWidth };
            SemanticProperties.SetDescription(graph, "Training progress. Use the recorded period selector to read each value.");
            period.SelectedIndexChanged += (_, _) =>
            {
                if (period.SelectedIndex < 0)
                    return;
                plot.SelectedIndex = period.SelectedIndex;
                graph.Invalidate();
            };
            chart.Add(TwoColumns(MetricCard("Latest period", Format(values[^1].Totals, measure), PeachFill),
                MetricCard("Highest period", Format(peak.Totals, measure), SandFill)));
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
                row.BackgroundColor = selectedGroup ? Color.FromArgb("#C6F432") : PeachFill;
                row.TextColor = selectedGroup ? KineticLogPage.Canvas : Ink;
                var bar = new ProgressBar
                {
                    Progress = (double)((group.Totals.Value(measure) ?? 0) / max),
                    ProgressColor = Color.FromArgb("#C6F432")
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

    private static View MetricCard(string caption, string value, Color fill, string? icon = null)
    {
        var title = new Label { Text = icon is null ? caption : $"{icon}  {caption}", TextColor = Ink, FontSize = 13 };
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
            ? settings.FormatMetric(value, measure)
            : "—";
}
