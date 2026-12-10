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
    private readonly VerticalStackLayout pulse = new() { Spacing = 9, IsVisible = false };
    private readonly VerticalStackLayout tabContent = new() { Spacing = 9 };
    private readonly ContentView pulseHero = new();
    private readonly ContentView pulseAction = new();
    private readonly Label emptyChart = PlanMeta("No completed working sets in this date range.");
    private readonly Border insightsCard;
    private readonly ScrollView scroller;
    private readonly Grid tabs = new() { ColumnSpacing = 10 };
    private readonly Button[] tabButtons = new Button[3];
    private readonly BoxView[] tabIndicators = new BoxView[3];
    private readonly VerticalStackLayout trendInsights = new() { Spacing = 6 };
    private int selectedTab;
    private WorkoutAnalyticsResponse? dayReport;
    private WorkoutAnalyticsTotals? priorTotals;
    private WorkoutAnalyticsResponse? report;
    private static readonly Color Ink = Color.FromArgb("#F8FAFC");
    private static readonly Color PeachFill = Color.FromArgb("#171E2A");
    private static readonly Color SandFill = Color.FromArgb("#242E3F");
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
        scroller = (ScrollView)Content;
        var names = new[] { "Pulse", "Plans", "Output" };
        var icons = new[] { "⌁", "▦", "◷" };
        for (var index = 0; index < names.Length; index++)
        {
            var tab = index;
            var button = new Button { Text = names[tab], FontSize = 14, Padding = 0, MinimumHeightRequest = 44 };
            button.ImageSource = new FontImageSource { Glyph = icons[tab], Size = 15 };
            button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 5);
            var indicator = new BoxView { HeightRequest = 2, CornerRadius = 1, InputTransparent = true };
            button.Clicked += async (_, _) =>
            {
                if (selectedTab == tab || report is null) return;
                selectedTab = tab;
                StyleTabs();
                RenderTab();
                await scroller.ScrollToAsync(0, 0, false);
            };
            tabButtons[tab] = button;
            tabIndicators[tab] = indicator;
            tabs.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            tabs.Add(new VerticalStackLayout { Spacing = 0, Children = { button, indicator } }, tab);
        }
        StyleTabs();
        Content = null;
        Body.Padding = new Thickness(14, 8, 14, 14);
        var header = new VerticalStackLayout
        {
            Padding = new Thickness(14, 8, 14, 0), Spacing = 2,
            BackgroundColor = KineticLogPage.Surface, Children = { periods, tabs }
        };
        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        layout.Add(header, 0, 0);
        layout.Add(scroller, 0, 1);
        Content = layout;
        ToolbarItems.Add(FilterControls.Toolbar(EditFiltersAsync));
        var plus = new ToolbarItem { Text = "RepPath Plus", Order = ToolbarItemOrder.Secondary };
        plus.Clicked += async (_, _) => await Navigation.PushAsync(new RepPathPlusPage());
        ToolbarItems.Add(plus);
        Body.Spacing = 0;
        Results.Spacing = 0;
        metric.MaximumWidthRequest = 148;
        if (metric.Content is Button metricButton)
        {
            metricButton.FontSize = 12;
            metricButton.Padding = new Thickness(7, 0);
        }
        var chartHeader = WorkoutIcon.Header(Heading("Progress over time", 17), metric);
        progressCard = Panel(chartHeader, series, emptyChart, chart);
        insightsCard = Panel(Heading("Trend insights", 17), trendInsights);
        pulse.Add(pulseHero);
        pulse.Add(progressCard);
        pulse.Add(insightsCard);
        pulse.Add(pulseAction);
        Results.Add(pulse);
        Results.Add(tabContent);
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
            FilterControls.Field("Group by", group),
            FilledControl.Columns(FilterControls.Field("From date", draftFrom), FilterControls.Field("To date", draftTo)),
            FilterControls.Field("Interval", FilterControls.Segments(bucket, ["Day", "Week", "Month"]))
        } };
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
            if (!await FilterControls.ShowAsync(this, "Milestone filters", panel, reset)) return;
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
        if (editingFilters) return;
        if (report is null)
            await LoadAsync();
        else if (selectedTab == 1)
            RenderTab();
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
        dayReport = null;
        priorTotals = null;
        pulse.IsVisible = false;
        tabContent.Children.Clear();
        if (from.Date is not DateTime start || to.Date is not DateTime end || end < start || (end.Date - start.Date).TotalDays > 365)
        {
            tabContent.Add(Text("Choose a date range of up to 366 days."));
            return;
        }

        var bucket = (WorkoutAnalyticsInterval)interval.SelectedIndex;
        var path = FormattableString.Invariant(
            $"{MemberTrainingApi.SessionsPath}/analytics?fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}&grouping={grouping}&interval={bucket}&timeZoneId={Uri.EscapeDataString(TimeZoneInfo.Local.Id)}");
        report = await api.GetAsync<WorkoutAnalyticsResponse>(path);
        var allWorkouts = new WorkoutAnalyticsSeries("all", "All workouts", report.Totals, report.OverallPoints);
        var options = report.OverallPoints.Count > 0
            ? new[] { allWorkouts }.Concat(report.Series.Where(item => item.Key != allWorkouts.Key)).ToList()
            : report.Series.ToList();
        series.ItemsSource = options;
        series.IsVisible = options.Count > 1;
        series.SelectedIndex = options.Count > 0 ? 0 : -1;
        RenderTab();
        if (report.Interval == WorkoutAnalyticsInterval.Day)
        {
            dayReport = report;
        }
        else if (report.Totals.TrainingDays > 0)
        {
            var dailyPath = FormattableString.Invariant(
                $"{MemberTrainingApi.SessionsPath}/analytics?fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}&grouping=Overall&interval=Day&timeZoneId={Uri.EscapeDataString(TimeZoneInfo.Local.Id)}");
            try { dayReport = await api.GetAsync<WorkoutAnalyticsResponse>(dailyPath); }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException) { }
        }
        if (selectedTab == 1) RenderTab();
        else if (selectedTab == 0) DrawChart();
    }, "Could not load analytics. Check your profile and try again.");

    private void StyleTabs()
    {
        for (var i = 0; i < tabButtons.Length; i++)
        {
            var current = i == selectedTab;
            tabButtons[i].BackgroundColor = Colors.Transparent;
            tabButtons[i].TextColor = current ? KineticLogPage.Lime : KineticLogPage.Muted;
            tabButtons[i].FontAttributes = current ? FontAttributes.Bold : FontAttributes.None;
            tabIndicators[i].Color = current ? Color.FromArgb("#76DFB2") : Stroke;
            if (tabButtons[i].ImageSource is FontImageSource icon) icon.Color = tabButtons[i].TextColor;
            SemanticProperties.SetDescription(tabButtons[i], current ? $"{tabButtons[i].Text}, selected" : tabButtons[i].Text);
        }
    }

    private void RenderTab()
    {
        if (report is not { } snapshot) return;
        pulse.IsVisible = selectedTab == 0;
        tabContent.IsVisible = selectedTab != 0;
        tabContent.Children.Clear();
        switch (selectedTab)
        {
            case 1: RenderPlans(snapshot); break;
            case 2: RenderTotals(snapshot); break;
            default: RenderTrends(snapshot); break;
        }
    }

    private void RenderTrends(WorkoutAnalyticsResponse snapshot)
    {
        pulseHero.Content = ActivityCard(snapshot, FilterControls.Trigger(EditFiltersAsync), grouping);
        var hasSeries = series.SelectedItem is WorkoutAnalyticsSeries;
        emptyChart.IsVisible = !hasSeries;
        chart.IsVisible = hasSeries;
        insightsCard.IsVisible = hasSeries;
        if (hasSeries) DrawChart();
        pulseAction.Content = api.HasActivePlusMembership
            ? AppControls.Action("Exercise analytics", () => OpenExerciseAnalyticsAsync(snapshot), primary: false)
            : RepPathPlusPage.LockedButton(Navigation, "advanced analytics");
    }
    private void RenderPlans(WorkoutAnalyticsResponse snapshot)
    {
        var plans = snapshot.PlanAdherence;
        if (plans.Count == 0) tabContent.Add(Panel(Heading("Plan progress", 18), PlanMeta("No plan activity in this date range.")));
        if (plans.Count > 1)
        {
            var label = api.HasActivePlusMembership ? "Compare plans" : "Compare plans · Plus";
            tabContent.Add(AppControls.Action(label, () => RunAsync(async () =>
            {
                var profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
                api.HasActivePlusMembership = profile.HasActivePlusMembership;
                await Navigation.PushAsync(profile.HasActivePlusMembership
                    ? new PlanComparisonPage(snapshot)
                    : new RepPathPlusPage());
            }, "Could not check your membership. Try again."), primary: false));
        }
        ShowPlans("Active programs", plans.Where(plan => plan.CurrentWeekTarget.HasValue));

        var today = DateOnly.FromDateTime(DateTime.Today);
        var includesToday = snapshot.FromDate <= today && today <= snapshot.ToDate;
        var otherPlans = plans.Where(plan => !plan.CurrentWeekTarget.HasValue).ToArray();
        ShowPlans(includesToday && otherPlans.All(plan => plan.StartDate <= today)
            ? "Past programs" : "Programs in selected period", otherPlans);

        var days = TrainingDates();
        var end = snapshot.ToDate < today ? snapshot.ToDate : today;
        var weekStart = end.AddDays(-((int)end.DayOfWeek + 6) % 7);
        var week = new Grid { ColumnSpacing = 4 };
        for (var i = 0; i < 7; i++)
        {
            var date = weekStart.AddDays(i);
            var day = PlanMeta(date.ToString("ddd"));
            day.HorizontalTextAlignment = TextAlignment.Center;
            if (days.Contains(date)) day.TextColor = KineticLogPage.Lime;
            SemanticProperties.SetDescription(day, $"{date:d MMM}, {(days.Contains(date) ? "training logged" : "no training shown")}");
            week.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            week.Add(Pill(day), i);
        }
        var activeWeeks = days.Select(date => date.AddDays(-((int)date.DayOfWeek + 6) % 7)).ToHashSet();
        var cursor = activeWeeks.Contains(weekStart) ? weekStart : weekStart.AddDays(-7);
        var streak = 0;
        while (activeWeeks.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-7);
        }
        var targets = plans.Sum(plan => plan.TargetDays);
        var adherence = targets > 0 ? $"{100m * plans.Sum(plan => plan.CreditedDays) / targets:0}% of target in completed plan weeks" : "No completed plan weeks in this range";
        var caption = dayReport is null && snapshot.Totals.TrainingDays > 0 ? "Daily activity unavailable"
            : $"{streak} active {(streak == 1 ? "week" : "weeks")} in a row through this range";
        tabContent.Add(Panel(Heading("Streak & adherence", 18), week, PlanMeta(caption), PlanMeta(adherence)));
    }

    private HashSet<DateOnly> TrainingDates() => dayReport?.OverallPoints.Where(point => point.Totals.TrainingDays > 0)
        .Select(point => point.PeriodStart).ToHashSet() ?? [];

    private void RenderTotals(WorkoutAnalyticsResponse snapshot)
    {
        var totals = snapshot.Totals;
        var gold = Color.FromArgb("#E7CD79");
        var title = Heading("Total volume lifted", 15);
        var value = Heading(Format(totals, WorkoutAnalyticsMetric.Volume), 31);
        value.TextColor = gold;
        var volumeSummary = new VerticalStackLayout { Spacing = 4, Children =
            { title, value, PlanMeta($"{snapshot.FromDate:d MMM yyyy} – {snapshot.ToDate:d MMM yyyy}") } };
        var volumeIcon = new GraphicsView { WidthRequest = 52, HeightRequest = 52, Drawable = new VolumeIcon(), InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(volumeIcon, false);
        var hero = Panel(WorkoutIcon.Header(volumeSummary, volumeIcon));
        hero.Background = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb("#2B271A"), 0), new(Color.FromArgb("#453D26"), 1)
        }, new Point(0, 0), new Point(1, 1));
        hero.Stroke = Color.FromArgb("#7F6D3F");
        if (priorTotals?.VolumeKg is > 0 && totals.VolumeKg is decimal volume)
        {
            var change = (volume - priorTotals.VolumeKg.Value) / priorTotals.VolumeKg.Value;
            var comparison = PlanMeta($"{change:+0%;-0%;0%} vs prior period");
            comparison.TextColor = change >= 0 ? Color.FromArgb("#9CE29A") : KineticLogPage.Muted;
            volumeSummary.Add(comparison);
        }
        tabContent.Add(hero);
        tabContent.Add(TileGrid(2,
            TotalTile("Workouts", totals.Workouts.ToString("N0"), "↻", "#FC957D"),
            TotalTile("Exercises done", totals.ExercisesPerformed.ToString("N0"), "☷", "#81DF9C"),
            TotalTile("Total reps", Format(totals, WorkoutAnalyticsMetric.Reps), "⇄", "#70D3E9"),
            TotalTile("Working sets", totals.Sets.ToString("N0"), "▤", "#A4D48D")));
        tabContent.Add(Heading("Period achievements", 18));
        if (totals.PeakWeightKg is > 0)
        {
            var best = Panel(Heading("Heaviest set", 15), PlanMeta(settings.FormatWeight(totals.PeakWeightKg.Value)));
            best.BackgroundColor = Color.FromArgb("#332D20");
            best.Stroke = Color.FromArgb("#7F6D3F");
            tabContent.Add(best);
        }
        if (totals.PeakReps is > 0) tabContent.Add(Panel(PlanMeta($"Most reps in a set · {totals.PeakReps:N0}")));
        tabContent.Add(Panel(PlanMeta($"{totals.TrainingDays:N0} training days in this period")));
    }
    private Task OpenExerciseAnalyticsAsync(WorkoutAnalyticsResponse snapshot) => RunAsync(async () =>
    {
        var scope = new ExerciseAnalyticsScope(snapshot.FromDate, snapshot.ToDate, Interval: snapshot.Interval,
            InitialMetric: (WorkoutAnalyticsMetric)metric.SelectedIndex switch
            {
                WorkoutAnalyticsMetric.PeakWeight => 1,
                WorkoutAnalyticsMetric.ExerciseTime or WorkoutAnalyticsMetric.CardioMinutes => 2,
                _ => 0
            });
        if (grouping == WorkoutAnalyticsGrouping.Exercise &&
            series.SelectedItem is WorkoutAnalyticsSeries selected && Guid.TryParse(selected.Key, out var selectedId))
        {
            await Navigation.PushAsync(new ExerciseAnalyticsPage(api, settings, selectedId, selected.Label, scope));
            return;
        }

        var exerciseReport = snapshot;
        if (grouping != WorkoutAnalyticsGrouping.Exercise)
        {
            var route = FormattableString.Invariant(
                $"{MemberTrainingApi.SessionsPath}/analytics?fromDate={scope.From:yyyy-MM-dd}&toDate={scope.To:yyyy-MM-dd}&grouping=Exercise&interval={scope.Interval}&timeZoneId={Uri.EscapeDataString(TimeZoneInfo.Local.Id)}");
            exerciseReport = await api.GetAsync<WorkoutAnalyticsResponse>(route);
        }
        var exercises = exerciseReport.Series.Where(item => Guid.TryParse(item.Key, out _)).OrderBy(item => item.Label).ToArray();
        if (exercises.Length == 0)
        {
            await AppControls.ShowNoticeAsync(this, "Exercise analytics", "No exercises have recorded sets in this date range.");
            return;
        }

        var options = new VerticalStackLayout { Spacing = 6 };
        var page = new ContentPage
        {
            Title = "Choose an exercise", BackgroundColor = KineticLogPage.Canvas,
            Content = new ScrollView { Content = options, Padding = 16 }
        };
        foreach (var item in exercises)
            options.Add(AppControls.Action(item.Label, () => Navigation.PushAsync(new ExerciseAnalyticsPage(api, settings,
                Guid.Parse(item.Key), item.Label, scope)), primary: false));
        await Navigation.PushAsync(page);
    }, "Could not load exercise analytics. Try again.");

    private Border ActivityCard(WorkoutAnalyticsResponse result, Button filters, WorkoutAnalyticsGrouping grouping)
    {
        var heading = Heading($"{result.Totals.TrainingDays:N0} {(result.Totals.TrainingDays == 1 ? "Training Day" : "Training Days")}", 23);
        var dates = PlanMeta($"{result.FromDate:d MMM yyyy} – {result.ToDate:d MMM yyyy}");
        var chips = FilterControls.ChipRow();
        FilterControls.ShowChips(chips, $"Interval · {result.Interval}",
            grouping == WorkoutAnalyticsGrouping.Overall ? null : $"Grouped by {grouping}");
        filters.HorizontalOptions = LayoutOptions.Start;
        filters.Padding = new Thickness(8, 0);
        filters.FontSize = 12;
        var badge = new GraphicsView
        {
            HeightRequest = 58, WidthRequest = 58, Drawable = new TrainingDayIcon(), InputTransparent = true
        };
        AutomationProperties.SetIsInAccessibleTree(badge, false);

        var summary = new VerticalStackLayout { Spacing = 5, Children = { heading, dates } };
        var header = WorkoutIcon.Header(summary, filters);
        var days = TrainingDates();
        var heatmap = new Grid { ColumnSpacing = 3 };
        for (var i = 0; i < 7; i++)
        {
            var date = result.ToDate.AddDays(i - 6);
            var logged = days.Contains(date);
            var caption = PlanMeta(date.ToString("ddd"));
            caption.FontSize = 10;
            caption.HorizontalTextAlignment = TextAlignment.Center;
            var dot = new Microsoft.Maui.Controls.Shapes.Ellipse { WidthRequest = 9, HeightRequest = 9,
                HorizontalOptions = LayoutOptions.Center, Fill = new SolidColorBrush(logged ? Color.FromArgb("#74D9B0") : Stroke) };
            var cell = new VerticalStackLayout { Spacing = 3, Children = { dot, caption } };
            SemanticProperties.SetDescription(cell, $"{date:d MMM}, {(logged ? "training logged" : "no activity shown")}");
            heatmap.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            heatmap.Add(cell, i);
        }
        var streak = new VerticalStackLayout { Spacing = 5, Children = { PlanMeta("Activity · last 7 days"), heatmap } };
        if (grouping != WorkoutAnalyticsGrouping.Overall) streak.Add(chips);
        return Panel(header, new BoxView { HeightRequest = 1, Color = Stroke }, WorkoutIcon.Header(streak, badge));
    }

    private sealed class PlanComparisonPage : MemberContentPage
    {
        internal PlanComparisonPage(WorkoutAnalyticsResponse snapshot) : base("Compare plans")
        {
            Body.Add(PlanMeta($"{snapshot.FromDate:d MMM yyyy} – {snapshot.ToDate:d MMM yyyy}"));
            Body.Add(PlanMeta("Target attainment uses completed plan weeks within the selected dates."));
            foreach (var plan in snapshot.PlanAdherence)
            {
                var target = plan.TargetPercent is int percent
                    ? $"{percent}% of target · {PlanOutcome(plan)}"
                    : PlanOutcome(plan);
                Body.Add(Panel(Heading(plan.PlanName, 16), PlanMeta($"Started {plan.StartDate:d MMM yyyy}"),
                    PlanMeta(target),
                    PlanMeta($"{plan.LoggedTrainingDays} training days logged · {plan.DaysPerWeek} days/week target")));
            }
        }
    }

    private void ShowPlans(string title, IEnumerable<WorkoutPlanAdherence> plans)
    {
        var entries = plans.ToArray();
        if (entries.Length == 0) return;
        tabContent.Add(Heading($"{title} ({entries.Length})"));
        foreach (var plan in entries)
            tabContent.Add(plan.CurrentWeekTarget is int target ? ActivePlanCard(plan, target) : HistoryPlanRow(plan));
    }

    private Border ActivePlanCard(WorkoutPlanAdherence plan, int target)
    {
        var week = DateOnly.FromDateTime(DateTime.Today).DayNumber - plan.StartDate.DayNumber < 7
            ? "First plan week" : "This plan week";
        var remaining = Math.Max(0, target - plan.CurrentWeekCompleted);
        var next = remaining == 0 ? "Weekly target met" : $"{remaining} {(remaining == 1 ? "day" : "days")} to go";
        var track = new Grid { ColumnSpacing = 4 };
        for (var day = 0; day < target; day++)
        {
            track.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            track.Add(new BoxView { HeightRequest = 5, CornerRadius = 2,
                Color = day < plan.CurrentWeekCompleted ? Color.FromArgb("#7AE0B1") : Stroke }, day);
        }
        SemanticProperties.SetDescription(track, $"{plan.CurrentWeekCompleted} of {target} training days completed");
        var details = PlanDetails(plan, includeTarget: true);
        var weekPill = Pill(PlanMeta(week));
        weekPill.HorizontalOptions = LayoutOptions.Start;
        var schedule = AppControls.Action("View schedule",
            () => Navigation.PushAsync(new WorkoutSchedulePage(api, plan.AssignmentId, plan.StartDate)), primary: false);
        schedule.BackgroundColor = Colors.Transparent;
        schedule.BorderWidth = 0;
        schedule.MinimumHeightRequest = 44;
        schedule.FontSize = 12;
        schedule.Padding = new Thickness(2, 0);
        schedule.TextColor = KineticLogPage.Muted;
        return Panel(Heading(plan.PlanName, 16), PlanMeta($"Started {plan.StartDate:d MMM yyyy}"),
            track, WorkoutIcon.Header(PlanMeta($"{plan.CurrentWeekCompleted}/{target} training days met"), PlanMeta(next)),
            weekPill, new BoxView { HeightRequest = 1, Color = Stroke },
            WorkoutIcon.Header(schedule, DetailsButton(plan, details)), details);
    }

    private static Border HistoryPlanRow(WorkoutPlanAdherence plan)
    {
        var outcome = plan.TargetPercent is int percent ? $"{percent}% of target · {PlanOutcome(plan)}" : PlanOutcome(plan);
        var status = new Label
        {
            Text = plan.TargetPercent >= 100 ? "●" : "◷", TextColor = KineticLogPage.Cyan, FontSize = 22,
            VerticalOptions = LayoutOptions.Center
        };
        AutomationProperties.SetIsInAccessibleTree(status, false);
        var details = PlanDetails(plan, includeTarget: false);
        var row = new Grid { ColumnSpacing = 9, ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        row.Add(status, 0);
        row.Add(new VerticalStackLayout { Spacing = 3, Children = { Heading(plan.PlanName, 16), PlanMeta($"Started {plan.StartDate:d MMM yyyy}"), Pill(PlanMeta(outcome)) } }, 1);
        row.Add(DetailsButton(plan, details, compact: true), 2);
        return Panel(row, details);
    }
    private static string PlanOutcome(WorkoutPlanAdherence plan) => plan.TargetPercent.HasValue
        ? $"{plan.CreditedDays} of {plan.TargetDays} target days met"
        : "No completed weeks in this period";

    private static Label PlanMeta(string text) => new()
    {
        Text = text,
        TextColor = KineticLogPage.Muted,
        FontSize = 13
    };

    private static VerticalStackLayout PlanDetails(WorkoutPlanAdherence plan, bool includeTarget)
    {
        var details = new VerticalStackLayout { Spacing = 5, IsVisible = false };
        if (includeTarget && plan.TargetPercent.HasValue)
            details.Add(PlanMeta($"Completed weeks · {PlanOutcome(plan)}"));
        details.Add(PlanMeta($"Weekly target · {plan.DaysPerWeek} days"));
        details.Add(PlanMeta($"Selected period · {plan.LoggedTrainingDays} training days logged"));
        if (plan.PlannedExercises > 0)
            details.Add(PlanMeta($"{plan.CompletedExercises} of {plan.PlannedExercises} exercises completed in finished workouts"));
        return details;
    }

    private static Button DetailsButton(WorkoutPlanAdherence plan, View details, bool compact = false)
    {
        var toggle = TextAction("View details  ▾", () =>
        {
            details.IsVisible = !details.IsVisible;
            return Task.CompletedTask;
        });
        toggle.HorizontalOptions = LayoutOptions.Start;
        toggle.MinimumHeightRequest = 44;
        toggle.Padding = new Thickness(0, 3);
        toggle.BorderWidth = 0;
        toggle.BackgroundColor = Colors.Transparent;
        toggle.TextColor = KineticLogPage.Muted;
        toggle.FontSize = 13;
        void Update()
        {
            var action = details.IsVisible ? "Hide details" : "View details";
            toggle.Text = compact ? (details.IsVisible ? "▴" : "▾") : $"{action}  {(details.IsVisible ? "▴" : "▾")}";
            SemanticProperties.SetDescription(toggle, $"{action} for {plan.PlanName}, started {plan.StartDate:d MMM yyyy}");
        }
        details.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsVisible)) Update();
        };
        Update();
        return toggle;
    }

    private void DrawChart()
    {
        chart.Children.Clear();
        trendInsights.Children.Clear();
        if (report is null || series.SelectedItem is not WorkoutAnalyticsSeries selected || metric.SelectedIndex < 0)
            return;

        var measure = (WorkoutAnalyticsMetric)metric.SelectedIndex;
        var values = selected.Points.Where(point => point.Totals.Value(measure).HasValue).ToList();
        if (values.Count == 0)
        {
            trendInsights.Add(PlanMeta("No insights for this metric in the selected range."));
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
                SelectedIndex = values.IndexOf(peak)
            };
            var plot = new WorkoutAnalyticsPlot(values, measure, scale, selectedColor: KineticLogPage.Cyan, barColor: KineticLogPage.Cyan, axisLabel: value => settings.FormatMetric(value, measure), gradient: true);
            plot.SelectedIndex = values.IndexOf(peak);
            var graph = new GraphicsView { Drawable = plot, HeightRequest = 150, MinimumWidthRequest = plot.MinimumWidth, HorizontalOptions = LayoutOptions.Fill };
            SemanticProperties.SetDescription(graph, "Training progress. Use the recorded period selector to read each value.");
            period.SelectedIndexChanged += (_, _) =>
            {
                if (period.SelectedIndex < 0)
                    return;
                plot.SelectedIndex = period.SelectedIndex;
                graph.Invalidate();
            };
            var scroller = new ScrollView { Content = graph, Orientation = ScrollOrientation.Horizontal, HeightRequest = 158 };
            graph.SizeChanged += async (_, _) =>
            {
                if (scroller.Width > 0 && graph.Width > scroller.Width && scroller.ScrollX == 0)
                    await scroller.ScrollToAsync(graph.Width - scroller.Width, 0, false);
            };
            if (period.Content is Button dateButton)
            {
                dateButton.FontSize = 11;
                dateButton.Padding = new Thickness(6, 0);
                dateButton.HorizontalOptions = LayoutOptions.Center;
            }
            chart.Add(period);
            chart.Add(scroller);
            var average = values.Average(point => point.Totals.Value(measure)!.Value);
            var averageText = measure is WorkoutAnalyticsMetric.Volume or WorkoutAnalyticsMetric.PeakWeight or
                WorkoutAnalyticsMetric.ExerciseTime or WorkoutAnalyticsMetric.CardioMinutes
                ? settings.FormatMetric(average, measure) : average.ToString("0.#");
            var previousValue = values.Count > 1 ? values[^2].Totals.Value(measure) : null;
            var recentValue = values[^1].Totals.Value(measure)!.Value;
            var delta = previousValue is > 0 ? $"{(recentValue - previousValue.Value) / previousValue.Value:+0%;-0%;0%} vs prior recorded period" : "More data needed";
            trendInsights.Add(TileGrid(2, Readout("Latest period", Format(values[^1].Totals, measure)),
                Readout("Peak period", Format(peak.Totals, measure)),
                Readout($"Avg / {report.Interval.ToString().ToLowerInvariant()}", averageText), Readout("Trend", delta)));

            var volumes = selected.Points.TakeLast(2).Select(point => point.Totals.VolumeKg).ToArray();
            if (volumes is [decimal previous, decimal latest] && previous > 0)
                trendInsights.Add(Pill(PlanMeta($"Volume trend · {(latest - previous) / previous:P0} vs previous recorded period")));
            var topDays = TrainingDates().GroupBy(date => date.DayOfWeek).OrderByDescending(days => days.Count()).ToArray();
            if (topDays.Length > 0)
            {
                var top = topDays.TakeWhile(days => days.Count() == topDays[0].Count()).Select(days => days.Key);
                trendInsights.Add(Pill(PlanMeta($"Most active · {string.Join(", ", top)}")));
            }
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



    private static Grid TileGrid(int columns, params View[] tiles)
    {
        var grid = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        for (var column = 0; column < columns; column++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var index = 0; index < tiles.Length; index++)
        {
            if (index % columns == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(tiles[index], index % columns, index / columns);
        }
        return grid;
    }

    private static Border Panel(params View[] children)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        foreach (var child in children) stack.Add(child);
        return new Border { BackgroundColor = PeachFill, Stroke = Stroke, Padding = 10,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 13 }, Content = stack };
    }

    private static Border Pill(View content) => new()
    {
        BackgroundColor = SandFill, StrokeThickness = 0, Padding = new Thickness(6, 4),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Content = content
    };

    private static View Readout(string title, string value)
    {
        var caption = PlanMeta(title);
        caption.FontSize = 11;
        caption.HorizontalTextAlignment = TextAlignment.Center;
        var number = Heading(value, 13);
        number.HorizontalTextAlignment = TextAlignment.Center;
        return Pill(new VerticalStackLayout { Spacing = 1, Children = { caption, number } });
    }

    private static Border TotalTile(string title, string value, string symbol, string color)
    {
        var mark = new Label { Text = symbol, TextColor = Color.FromArgb(color), FontSize = 16, VerticalOptions = LayoutOptions.Center };
        AutomationProperties.SetIsInAccessibleTree(mark, false);
        var caption = PlanMeta(title);
        caption.FontSize = 11;
        var row = new Grid { ColumnSpacing = 5, ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        row.Add(mark, 0);
        row.Add(new VerticalStackLayout { Spacing = 2, Children = { caption, Heading(value, 14) } }, 1);
        return Panel(row);
    }

    private sealed class VolumeIcon : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            canvas.FillColor = Color.FromArgb("#D5BA68");
            for (var layer = 0; layer < 5; layer++)
            {
                var width = 14 + layer * 7;
                canvas.FillRoundedRectangle((bounds.Width - width) / 2, 8 + layer * 7, width, 5, 2);
            }
        }
    }

    private sealed class TrainingDayIcon : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            var size = Math.Min(bounds.Width, bounds.Height) - 9;
            if (size <= 0) return;
            canvas.StrokeSize = 5;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeColor = SandFill;
            canvas.DrawEllipse(4, 4, size, size);
            canvas.StrokeColor = KineticLogPage.Cyan;
            canvas.DrawArc(4, 4, size, size, 90, 320, true, false);
            canvas.StrokeColor = Color.FromArgb("#8FD381");
            canvas.DrawArc(4, 4, size, size, 310, 190, true, false);

            canvas.StrokeSize = 2;
            canvas.StrokeColor = KineticLogPage.Muted;
            canvas.DrawRoundedRectangle(18, 20, 21, 18, 3);
            canvas.DrawLine(18, 26, 39, 26);
            canvas.DrawLine(23, 17, 23, 23);
            canvas.DrawLine(34, 17, 34, 23);
            canvas.FillColor = KineticLogPage.Muted;
            canvas.FillCircle(28.5f, 32, 1.6f);
        }
    }
    private string Format(WorkoutAnalyticsTotals totals, WorkoutAnalyticsMetric measure) =>
        totals.Value(measure) is decimal value
            ? settings.FormatMetric(value, measure)
            : "—";
}
