using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutAnalyticsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly AppDateField from = new() { Date = DateTime.Today.AddDays(-83) };
    private readonly AppDateField to = new() { Date = DateTime.Today };
    private WorkoutAnalyticsGrouping grouping;
    private readonly AppSelectionField interval = new() { Title = "Interval" };
    private readonly AppSelectionField metric = new() { Title = "Metric" };
    private readonly AppSelectionField series = new() { Title = "Series", ItemDisplayBinding = new Binding(nameof(WorkoutAnalyticsSeries.Label)) };
    private readonly VerticalStackLayout chart = new() { Spacing = 8 };
    private readonly Border progressCard;
    private WorkoutAnalyticsResponse? report;
    private static readonly Color Ink = Color.FromArgb("#F8FAFC");
    private static readonly Color PeachFill = Color.FromArgb("#151921");
    private static readonly Color SandFill = Color.FromArgb("#1F2430");
    private static readonly Color Stroke = Color.FromArgb("#303848");

    private MemberAppSettings settings = new();
    private readonly SegmentedPills periods;
    private bool editingFilters;

    public WorkoutAnalyticsPage(MemberTrainingApi api) : base("Personal Milestones")
    {
        this.api = api;
        interval.ItemsSource = Enum.GetNames<WorkoutAnalyticsInterval>();
        interval.SelectedIndex = 1;
        metric.ItemsSource = new[] { "Workouts", "Working sets", "Reps", "Training volume", "Heaviest set", "Recorded exercise time", "Training days", "Exercises completed", "Most reps in a set", "Cardio time" };
        metric.SelectedIndex = (int)WorkoutAnalyticsMetric.Workouts;
        metric.SelectedIndexChanged += (_, _) => DrawChart();
        series.SelectedIndexChanged += (_, _) => DrawChart();
        var ranges = new[] { 7, 30, 365 };
        periods = new SegmentedPills(["Week", "Month", "Year", "Custom"], index =>
            index < ranges.Length ? SetRangeAsync(ranges[index]) : EditFiltersAsync());
        void SyncPeriod()
        {
            var today = DateTime.Today;
            var selected = to.Date == today && from.Date is DateTime start
                ? Array.IndexOf(ranges, (today - start.Date).Days + 1) : -1;
            periods.Select(selected < 0 ? ranges.Length : selected);
        }
        from.DateSelected += (_, _) => SyncPeriod();
        to.DateSelected += (_, _) => SyncPeriod();
        SyncPeriod();
        Body.Children.RemoveAt(0);
        Body.Add(periods);
        var selection = new HorizontalStackLayout { Spacing = 8, Children = { metric, series } };
        progressCard = Card(Heading("Progress over time"),
            new ScrollView { Content = selection, Orientation = ScrollOrientation.Horizontal,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Never }, chart);
        AddResults();
    }

    private async Task EditFiltersAsync()
    {
        var groups = new (WorkoutAnalyticsGrouping Value, string Label)[]
        {
            (WorkoutAnalyticsGrouping.Overall, "Overall"), (WorkoutAnalyticsGrouping.Plan, "Workout plan"),
            (WorkoutAnalyticsGrouping.Exercise, "Exercise"), (WorkoutAnalyticsGrouping.BodyPart, "Body part"),
            (WorkoutAnalyticsGrouping.MuscleGroup, "Muscle group"), (WorkoutAnalyticsGrouping.Weekday, "Day of week"),
            (WorkoutAnalyticsGrouping.Equipment, "Equipment"), (WorkoutAnalyticsGrouping.Source, "Logging source")
        };
        var group = new AppSelectionField { Title = "Group by", ItemsSource = groups.Select(item => item.Label).ToArray(),
            SelectedIndex = Array.FindIndex(groups, item => item.Value == grouping) };
        var draftFrom = new AppDateField { Title = "From date", Date = from.Date };
        var draftTo = new AppDateField { Title = "To date", Date = to.Date };
        var bucket = new AppSelectionField { Title = "Interval", ItemsSource = interval.ItemsSource, SelectedIndex = interval.SelectedIndex };
        var panel = new VerticalStackLayout { Spacing = 8, Children =
        {
            group, TwoColumns(Field("From date", draftFrom), Field("To date", draftTo)), bucket
        } };
        var apply = new Button();
        AppControls.StyleButton(apply, "Apply");
        var reset = AppControls.Action("Reset", () =>
        {
            group.SelectedIndex = 0;
            draftFrom.Date = DateTime.Today.AddDays(-83);
            draftTo.Date = DateTime.Today;
            bucket.SelectedIndex = 1;
            return Task.CompletedTask;
        }, primary: false);
        editingFilters = true;
        try
        {
            if (!await AppControls.ShowPanelAsync(this, "Milestone filters", panel, apply, reset)) return;
            grouping = groups[group.SelectedIndex].Value;
            from.Date = draftFrom.Date;
            to.Date = draftTo.Date;
            interval.SelectedIndex = bucket.SelectedIndex;
            await LoadAsync();
        }
        finally { editingFilters = false; }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (report is null && !editingFilters)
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
        if (from.Date is not DateTime start || to.Date is not DateTime end || end < start || (end.Date - start.Date).TotalDays > 365)
        {
            Results.Add(Text("Choose a date range of up to 366 days."));
            return;
        }

        var bucket = (WorkoutAnalyticsInterval)interval.SelectedIndex;
        var path = FormattableString.Invariant(
            $"{MemberTrainingApi.SessionsPath}/analytics?fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}&grouping={grouping}&interval={bucket}&timeZoneId={Uri.EscapeDataString(TimeZoneInfo.Local.Id)}");
        report = await api.GetAsync<WorkoutAnalyticsResponse>(path);
        Results.Add(ActivityCard(report, AppControls.Action("Filters", EditFiltersAsync, primary: false)));
        var totals = report.Totals;

        if (report.OverallPoints.Count == 0 && report.Series.Count == 0)
            Results.Add(Card(Heading("Progress over time"), Text("No completed working sets in this date range.")));
        else
        {
            Results.Add(progressCard);
            var allWorkouts = new WorkoutAnalyticsSeries("all", "All workouts", report.Totals, report.OverallPoints);
            var options = report.OverallPoints.Count > 0
                ? new[] { allWorkouts }.Concat(report.Series.Where(item => item.Key != allWorkouts.Key)).ToList()
                : report.Series.ToList();
            series.ItemsSource = options;
            series.IsVisible = options.Count > 1;
            series.SelectedIndex = 0;
            DrawChart();
        }

        var plans = report.PlanAdherence;
        ShowPlans("Active plans", plans.Where(plan => plan.CurrentWeekTarget.HasValue));
        Results.Add(Heading("Activity totals"));
        Results.Add(TwoColumns(MetricCard("Workouts", totals.Workouts.ToString("N0"), SandFill),
            MetricCard("Exercises completed", totals.ExercisesPerformed.ToString("N0"), PeachFill)));
        Results.Add(TwoColumns(MetricCard("Reps", Format(totals, WorkoutAnalyticsMetric.Reps), SandFill),
            MetricCard("Training volume", Format(totals, WorkoutAnalyticsMetric.Volume), PeachFill)));
        Results.Add(MetricCard("Working sets", totals.Sets.ToString("N0"), PeachFill));
        var today = DateOnly.FromDateTime(DateTime.Today);
        var includesToday = report.FromDate <= today && today <= report.ToDate;
        var otherPlans = plans.Where(plan => !plan.CurrentWeekTarget.HasValue).ToArray();
        ShowPlans(includesToday && otherPlans.All(plan => plan.StartDate <= today)
            ? "Past plans" : "Plans in selected period", otherPlans);
    }, "Could not load analytics. Check your profile and try again.");

    private static Border ActivityCard(WorkoutAnalyticsResponse result, Button filters)
    {
        var heading = Heading($"{result.Totals.TrainingDays:N0} training days", 28);
        heading.TextColor = Colors.White;
        var dates = Text($"{result.FromDate:d MMM yyyy} – {result.ToDate:d MMM yyyy}");
        dates.TextColor = Color.FromArgb("#A3AEC0");
        var datesAndFilters = WorkoutIcon.Header(dates, filters);
        var content = new VerticalStackLayout { Spacing = 8, Children = { heading, datesAndFilters } };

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

    private void ShowPlans(string title, IEnumerable<WorkoutPlanAdherence> plans)
    {
        var entries = plans.ToArray();
        if (entries.Length == 0) return;

        Results.Add(Heading(title));
        var today = DateOnly.FromDateTime(DateTime.Today);
        foreach (var plan in entries)
        {
            var rows = new List<View>
            {
                Heading(plan.PlanName),
                Text($"Started {plan.StartDate:d MMM yyyy} · {plan.DaysPerWeek} target days/week")
            };
            var details = new VerticalStackLayout { Spacing = 6, IsVisible = false };
            if (plan.CurrentWeekTarget is int weeklyTarget)
            {
                var label = Text(today.DayNumber - plan.StartDate.DayNumber < 7 ? "First plan week" : "This plan week");
                label.TextColor = KineticLogPage.Muted;
                var count = Heading($"{plan.CurrentWeekCompleted}/{weeklyTarget} days", 18);
                count.TextColor = plan.CurrentWeekCompleted >= weeklyTarget ? KineticLogPage.Lime : Ink;
                rows.Add(WorkoutIcon.Header(label, count));

                var track = new Grid { ColumnSpacing = 5 };
                for (var day = 0; day < weeklyTarget; day++)
                {
                    track.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    track.Add(new Border
                    {
                        HeightRequest = 5, StrokeThickness = 0,
                        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 3 },
                        BackgroundColor = day < plan.CurrentWeekCompleted ? KineticLogPage.Lime : KineticLogPage.Line
                    }, day);
                }
                SemanticProperties.SetDescription(track, $"{plan.CurrentWeekCompleted} of {weeklyTarget} training days completed this week");
                rows.Add(track);
            }

            if (plan.TargetPercent is int percent)
            {
                var summary = plan.CreditedDays == plan.TargetDays
                    ? $"Target met · {plan.CreditedDays} of {plan.TargetDays} days"
                    : $"{percent}% of target · {plan.CreditedDays} of {plan.TargetDays} days";
                var target = Text(summary);
                var progress = PlanProgress(plan.CreditedDays, plan.TargetDays);
                if (plan.CurrentWeekTarget.HasValue)
                {
                    details.Add(Text("Completed plan weeks"));
                    details.Add(target);
                    details.Add(progress);
                }
                else
                {
                    rows.Add(target);
                    rows.Add(progress);
                }
            }
            else if (!plan.CurrentWeekTarget.HasValue)
                rows.Add(Text("No completed plan weeks in the selected period."));

            details.Add(Text($"Selected period · {plan.LoggedTrainingDays} training days logged"));
            if (plan.PlannedExercises > 0)
                details.Add(Text($"{plan.CompletedExercises} of {plan.PlannedExercises} exercises completed in finished workouts"));

            var toggle = new Button
            {
                Text = "Plan details  ▾", HorizontalOptions = LayoutOptions.Start, MinimumHeightRequest = 44,
                FontSize = 13, Padding = new Thickness(0, 3), TextColor = KineticLogPage.Muted,
                BackgroundColor = Colors.Transparent
            };
            toggle.Clicked += (_, _) =>
            {
                details.IsVisible = !details.IsVisible;
                toggle.Text = details.IsVisible ? "Plan details  ▴" : "Plan details  ▾";
                SemanticProperties.SetDescription(toggle, $"{toggle.Text} for {plan.PlanName}, started {plan.StartDate:d MMM yyyy}");
            };
            SemanticProperties.SetDescription(toggle, $"Show details for {plan.PlanName}, started {plan.StartDate:d MMM yyyy}");
            rows.Add(toggle);
            rows.Add(details);
            Results.Add(Card(rows.ToArray()));
        }
    }

    private static ProgressBar PlanProgress(int completed, int target)
    {
        var progress = new ProgressBar
        {
            ProgressColor = KineticLogPage.Lime,
            Progress = Math.Clamp((double)completed / target, 0, 1)
        };
        SemanticProperties.SetDescription(progress, $"{completed} of {target} target days met");
        return progress;
    }

    private void DrawChart()
    {
        chart.Children.Clear();
        if (report is null || series.SelectedItem is not WorkoutAnalyticsSeries selected || metric.SelectedIndex < 0)
            return;

        var measure = (WorkoutAnalyticsMetric)metric.SelectedIndex;
        var values = selected.Points.Where(point => point.Totals.Value(measure).HasValue).ToList();
        if (values.Count == 0)
        {
            chart.Add(Text($"No {metric.SelectedItem?.ToString()?.ToLowerInvariant()} recorded for {selected.Label} in this period."));
            chart.Add(AppControls.Action("Show workout count", () =>
            {
                metric.SelectedIndex = (int)WorkoutAnalyticsMetric.Workouts;
                return Task.CompletedTask;
            }, primary: false));
        }
        else
        {
            var scale = Math.Max(1m, values.Max(point => point.Totals.Value(measure)!.Value));
            var peak = values.MaxBy(point => point.Totals.Value(measure))!;
            var period = new AppSelectionField
            {
                Title = "Recorded period",
                ItemsSource = values.Select(point => $"{point.PeriodStart:d MMM yyyy} · {Format(point.Totals, measure)}").ToList(),
                SelectedIndex = values.Count - 1
            };
            var plot = new WorkoutAnalyticsPlot(values, measure, scale, selectedColor: KineticLogPage.Cyan, barColor: KineticLogPage.Cyan, axisLabel: value => settings.FormatMetric(value, measure));
            var graph = new GraphicsView { Drawable = plot, HeightRequest = 200, WidthRequest = plot.MinimumWidth };
            SemanticProperties.SetDescription(graph, "Training progress. Use the recorded period selector to read each value.");
            period.SelectedIndexChanged += (_, _) =>
            {
                if (period.SelectedIndex < 0)
                    return;
                plot.SelectedIndex = period.SelectedIndex;
                graph.Invalidate();
            };
            chart.Add(new ScrollView { Content = graph, Orientation = ScrollOrientation.Horizontal, HeightRequest = 216 });
            chart.Add(TwoColumns(MetricCard("Latest period", Format(values[^1].Totals, measure), PeachFill),
                MetricCard("Highest period", Format(peak.Totals, measure), SandFill)));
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
            ? settings.FormatMetric(value, measure)
            : "—";
}
