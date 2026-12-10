using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutHistoryPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly AppDateField fromDate = new() { Title = "From date" };
    private readonly AppDateField toDate = new() { Title = "To date" };
    private readonly AppSelectionField statusFilter = new()
    {
        Title = "Workout status",
        ItemsSource = new[] { "All workouts", "Completed", "Cancelled" },
        SelectedIndex = 0
    };
    private readonly Grid week = DateGrid();
    private readonly VerticalStackLayout calendar = new() { Spacing = 8, IsVisible = false };
    private readonly Button monthToggle;
    private readonly Label monthTotals = Caption("");
    private readonly HorizontalStackLayout statusChips = new() { Spacing = 6 };
    private MemberAppSettings settings = new();
    private string search = "";
    private bool cardioOnly;
    private readonly Button retry;
    private readonly FlexLayout filterChips = FilterControls.ChipRow();
    private DateOnly anchor = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly? selectedDay;
    private bool editingFilters;
    private Dictionary<DateOnly, int> completedDays = [];

    public WorkoutHistoryPage(MemberTrainingApi api) : base("Workout History")
    {
        this.api = api;
        Body.Children.RemoveAt(0);
        Body.Padding = new Thickness(14, 12, 14, 18);

        monthToggle = TextAction("", async () =>
        {
            calendar.IsVisible = !calendar.IsVisible;
            RenderCalendar();
            if (calendar.IsVisible)
                await RunAsync(RefreshCalendarAsync, "Could not load calendar activity.");
        });
        monthToggle.BackgroundColor = Colors.Transparent;
        monthToggle.Padding = 0;
        monthToggle.HorizontalOptions = LayoutOptions.Start;
        monthToggle.FontSize = 16;
        monthToggle.FontAttributes = FontAttributes.Bold;
        monthToggle.TextColor = KineticLogPage.Ink;
        monthToggle.CornerRadius = 20;
        monthTotals.HorizontalTextAlignment = TextAlignment.End;
        Body.Add(HistoryPanel(new VerticalStackLayout { Spacing = 8, Children =
            { WorkoutIcon.Header(monthToggle, monthTotals), week, calendar } }));
        var searchAction = new ToolbarItem { Text = "Search history", IconImageSource = WorkoutIcon.Image("⌕") };
        searchAction.Clicked += async (_, _) =>
        {
            var value = await DisplayPromptAsync("Search workout history", "Search workouts, plans, or exercises",
                "Search", "Cancel", maxLength: 120, initialValue: search);
            if (value is null) return;
            search = value.Trim();
            await LoadAsync(1);
        };
        ToolbarItems.Add(searchAction);
        Body.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Content = statusChips });
        RenderStatusChips();

        ToolbarItems.Add(FilterControls.Toolbar(EditFiltersAsync));
        var pending = new ToolbarItem { Text = "Pending workout logs" };
        pending.Clicked += async (_, _) => await Navigation.PushAsync(new PendingExerciseLogsPage(api));
        ToolbarItems.Add(pending);
        Body.Add(filterChips);

        retry = TextAction("Retry history", () => LoadAsync(1));
        retry.IsVisible = false;
        Body.Add(retry);
        AddResults();
        RenderCalendar();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (editingFilters) return;
        await LoadAsync(1);
    }

    private void RenderStatusChips(int? total = null)
    {
        statusChips.Children.Clear();
        string[] labels = ["All", "Completed", "Cancelled", "Cardio"];
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var selected = index == 3 ? cardioOnly : statusFilter.SelectedIndex == index;
            var label = labels[index];
            var button = AppControls.Action(selected && total is int count ? $"{label} ({count})" : label, async () =>
            {
                if (index == 3) cardioOnly = !cardioOnly;
                else statusFilter.SelectedIndex = index;
                await LoadAsync(1);
            }, primary: false);
            button.MinimumHeightRequest = 44;
            button.FontSize = 12;
            button.CornerRadius = 21;
            button.Padding = new Thickness(11, 0);
            button.BackgroundColor = selected ? KineticLogPage.Lime : Color.FromArgb(index switch
            {
                1 => "#19312A", 2 => "#34271F", _ => "#1B2330"
            });
            button.TextColor = selected ? KineticLogPage.Canvas : Color.FromArgb(index switch
            {
                1 => "#84DAA5", 2 => "#F5B587", _ => "#C4CFDD"
            });
            SemanticProperties.SetDescription(button, selected ? $"{button.Text}, selected" : button.Text);
            statusChips.Add(button);
        }
    }

    private async Task EditFiltersAsync()
    {
        if (editingFilters) return;
        var status = FilterControls.Draft(statusFilter);
        var from = new AppDateField { Title = "From date", Date = fromDate.Date };
        var to = new AppDateField { Title = "To date", Date = toDate.Date };
        var panel = new VerticalStackLayout { Spacing = 12, Children =
        {
            FilterControls.Field("Workout status", FilterControls.Segments(status, ["All", "Completed", "Cancelled"])),
            FilledControl.Columns(FilterControls.Field("From date", from), FilterControls.Field("To date", to))
        } };
        var reset = AppControls.Action("Reset", () =>
        {
            status.SelectedIndex = 0;
            from.Date = to.Date = null;
            return Task.CompletedTask;
        }, primary: false);

        editingFilters = true;
        try
        {
            if (!await FilterControls.ShowAsync(this, "History filters", panel, reset)) return;
            statusFilter.SelectedIndex = status.SelectedIndex;
            fromDate.Date = from.Date;
            toDate.Date = to.Date;
        }
        finally { editingFilters = false; }
        await SelectDayAsync(null);
    }

    private Task SelectDayAsync(DateOnly? date)
    {
        selectedDay = date;
        if (date is DateOnly day) anchor = day;
        RenderCalendar();
        return LoadAsync(1);
    }

    private Task LoadAsync(int page, string? appliedQuery = null) => RunAsync(async () =>
    {
        retry.IsVisible = false;
        settings = await api.ReadSettingsAsync();
        FilterControls.ShowChips(filterChips, search.Length > 0 ? $"Search · {search}" : null,
            selectedDay?.ToString("d MMM yyyy"),
            selectedDay is null && fromDate.Date is DateTime start ? $"From {start:d MMM yyyy}" : null,
            selectedDay is null && toDate.Date is DateTime end ? $"Through {end:d MMM yyyy}" : null);
        var scope = new ExerciseAnalyticsScope(
            From: selectedDay ?? (fromDate.Date is DateTime first ? DateOnly.FromDateTime(first) : null),
            To: selectedDay ?? (toDate.Date is DateTime last ? DateOnly.FromDateTime(last) : null),
            IncludeCompleted: statusFilter.SelectedItem?.ToString() != "Cancelled");
        var query = appliedQuery;
        if (query is null)
        {
            if (selectedDay is null && fromDate.Date > toDate.Date)
            {
                Results.Children.Clear();
                Results.Add(Text("Choose an end date on or after the start date."));
                return;
            }
            query = statusFilter.SelectedIndex <= 0 ? "" : $"&status={Uri.EscapeDataString(statusFilter.SelectedItem?.ToString() ?? "")}";
            if (cardioOnly) query += "&cardioOnly=true";
            if (search.Length > 0) query += $"&search={Uri.EscapeDataString(search)}";
            if (selectedDay is DateOnly selected)
                query += $"&fromDate={selected:yyyy-MM-dd}&toDate={selected:yyyy-MM-dd}";
            else
            {
                if (fromDate.Date is DateTime from) query += $"&fromDate={from:yyyy-MM-dd}";
                if (toDate.Date is DateTime to) query += $"&toDate={to:yyyy-MM-dd}";
            }
        }

        WorkoutSessionHistoryResponse result;
        try
        {
            var route = $"{MemberTrainingApi.SessionsPath}/history?pageNumber={page}&pageSize=15{query}";
            result = await api.ReadCachedWorkoutAsync<WorkoutSessionHistoryResponse>(route);
        }
        catch (Exception error) when (IsRecoverable(error))
        {
            retry.IsVisible = true;
            throw;
        }

        if (page > Math.Max(1, result.TotalPages))
        {
            page = Math.Max(1, result.TotalPages);
            result = await api.GetAsync<WorkoutSessionHistoryResponse>(
                $"{MemberTrainingApi.SessionsPath}/history?pageNumber={page}&pageSize=15{query}");
        }

        RenderStatusChips(result.TotalRecords);
        Results.Children.Clear();
        if (selectedDay is not null)
            Results.Add(TextAction("Clear selected day", () => SelectDayAsync(null)));
        if (result.Sessions.Count == 0)
            Results.Add(Text("No workouts match this filter."));
        foreach (var month in result.Sessions.GroupBy(session => new DateOnly(session.WorkoutDate.Year, session.WorkoutDate.Month, 1)))
        {
            if (month.Key.Year != anchor.Year || month.Key.Month != anchor.Month)
                Results.Add(ExerciseSection.Band(month.Key.ToString("MMMM yyyy"), "◷", progress: true));
            foreach (var day in month.GroupBy(session => session.WorkoutDate))
            {
                var dayCount = day.Count();
                var count = Badge($"{dayCount} {(dayCount == 1 ? "workout" : "workouts")}", "#1F2A38", "#BBC7D5");
                Results.Add(WorkoutIcon.Header(Heading(day.Key.ToString("dddd, d MMMM"), 17), count));
                foreach (var session in day)
                    Results.Add(SessionCard(session, scope));
            }
        }
        if (result.TotalPages > 1)
            Results.Add(MemberPager.Create(page, result.TotalPages, async target =>
            {
                await LoadAsync(target, query);
                await MemberPager.ScrollToAsync(this, Results);
            }));
        if (page == 1) await RefreshCalendarAsync();
    }, "Could not load workout history. Tap Retry history to try again.");

    private View SessionCard(WorkoutSessionResponse session, ExerciseAnalyticsScope scope)
    {
        var completed = session.Status == "Completed";
        var cancelled = session.Status == "Cancelled";
        var status = Badge(session.Status, completed ? "#18382A" : cancelled ? "#392C20" : "#202B38",
            completed ? "#90E3AF" : cancelled ? "#F2B683" : "#C1CBD8");
        var category = session.WorkoutPlanId.HasValue ? session.WorkoutPlanName : "Standalone exercise";
        if (session.HealthSource is { } source) category = $"{category} · {source}";
        var metadata = new List<string> { DateTime.SpecifyKind(session.StartedAtUtc, DateTimeKind.Utc).ToLocalTime().ToString("h:mm tt"),
            FormatSetCount(session.CompletedSets) };
        if (session.PeakSetWeightKg is > 0) metadata.Add(settings.FormatWeight(session.PeakSetWeightKg.Value));
        if (session.RecordedVolumeKg is > 0) metadata.Add($"{settings.FormatWeight(session.RecordedVolumeKg.Value)} volume");
        if ((session.ExportDistanceMeters ?? session.HealthDistanceMeters) is > 0 and var distance)
            metadata.Add(settings.FormatDistance(distance));
        if (session.TotalDurationSeconds is > 0 and var duration && (session.ExportActivity is not null || session.HealthSource is not null))
            metadata.Add(settings.FormatTimer(duration));
        var title = new VerticalStackLayout
        {
            Spacing = 4, VerticalOptions = LayoutOptions.Center,
            Children = { Heading(session.WorkoutDayName, 17), Caption(category), Caption(string.Join(" · ", metadata)), status }
        };
        var open = WorkoutIcon.Create("↗", $"View summary for {session.WorkoutDayName}",
            () => Navigation.PushAsync(new WorkoutHistoryDetailPage(api, session.Id, scope)));
        open.CornerRadius = 24;
        open.BackgroundColor = Color.FromArgb("#213441");
        if (open.Source is FontImageSource icon) icon.Color = Color.FromArgb("#82D7ED");
        return HistoryPanel(WorkoutThumbnail.HistorySlot(session.ThumbnailUrl, WorkoutIcon.Header(title, open)));
    }
    private async Task RefreshCalendarAsync()
    {
        var start = MondayOf(new DateOnly(anchor.Year, anchor.Month, 1));
        var end = start.AddDays(41);
        var counts = new Dictionary<DateOnly, int>();
        var monthCount = 0;
        var monthSets = 0;
        decimal monthVolume = 0;
        try
        {
            WorkoutSessionHistoryResponse result;
            var page = 1;
            do
            {
                result = await api.GetAsync<WorkoutSessionHistoryResponse>(
                    $"{MemberTrainingApi.SessionsPath}/history?pageNumber={page++}&pageSize=50&fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}");
                foreach (var session in result.Sessions)
                {
                    if (session.Status == "Completed")
                        counts[session.WorkoutDate] = counts.GetValueOrDefault(session.WorkoutDate) + 1;
                    if (session.WorkoutDate.Year != anchor.Year || session.WorkoutDate.Month != anchor.Month) continue;
                    monthCount++;
                    monthSets += session.CompletedSets;
                    monthVolume += session.RecordedVolumeKg ?? 0;
                }
            } while (result.HasNextPage);
            completedDays = counts;
            monthTotals.Text = $"{monthCount} {(monthCount == 1 ? "workout" : "workouts")} · {FormatSetCount(monthSets)}" +
                (monthVolume > 0 ? $" · {settings.FormatWeight(monthVolume)}" : "");
            RenderCalendar();
        }
        catch (Exception error) when (IsRecoverable(error))
        {
            completedDays.Clear();
            monthTotals.Text = "";
            RenderCalendar();
            if (calendar.IsVisible)
                calendar.Add(Text("Could not load activity markers. Reopen the calendar to retry."));
        }
    }

    private void RenderCalendar()
    {
        var month = new DateOnly(anchor.Year, anchor.Month, 1);
        var monday = MondayOf(anchor);
        monthToggle.Text = $"▦  {month:MMMM yyyy}  {(calendar.IsVisible ? "⌃" : "⌄")}";
        SemanticProperties.SetDescription(monthToggle, $"{month:MMMM yyyy}, {(calendar.IsVisible ? "collapse" : "expand")} workout calendar");
        week.Children.Clear();
        for (var column = 0; column < 7; column++)
            week.Add(DateCell(monday.AddDays(column), monthly: false), column);

        calendar.Children.Clear();
        if (!calendar.IsVisible) return;
        var monthNav = WorkoutIcon.Header(Heading(month.ToString("MMMM yyyy")),
            WorkoutIcon.Create("‹", "Previous month", () => MoveMonthAsync(-1)),
            WorkoutIcon.Create("›", "Next month", () => MoveMonthAsync(1)));
        var days = DateGrid();
        for (var row = 0; row < 7; row++) days.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var first = MondayOf(month);
        for (var column = 0; column < 7; column++)
        {
            var name = Text(first.AddDays(column).ToString("ddd")[..1]);
            name.HorizontalTextAlignment = TextAlignment.Center;
            name.TextColor = KineticLogPage.Muted;
            days.Add(name, column);
        }
        for (var index = 0; index < 42; index++)
            days.Add(DateCell(first.AddDays(index), monthly: true), index % 7, 1 + index / 7);
        calendar.Add(Card(monthNav, days));
    }

    private Task MoveMonthAsync(int offset)
    {
        anchor = new DateOnly(anchor.Year, anchor.Month, 1).AddMonths(offset);
        RenderCalendar();
        return RunAsync(RefreshCalendarAsync, "Could not load calendar activity.");
    }

    private View DateCell(DateOnly date, bool monthly)
    {
        var count = completedDays.GetValueOrDefault(date);
        var selected = selectedDay == date;
        var today = !monthly && selectedDay is null && date == DateOnly.FromDateTime(DateTime.Today);
        var button = TextAction(monthly ? $"{date.Day}" : $"{date:ddd}"[..1] + $"\n{date.Day}", () => SelectDayAsync(date));
        button.Padding = 0;
        button.CornerRadius = 18;
        button.MinimumWidthRequest = 0;
        button.MinimumHeightRequest = monthly ? 40 : 60;
        button.FontSize = 14;
        button.FontAttributes = FontAttributes.Bold;
        button.BorderWidth = selected || today ? 1.5 : 0;
        button.BorderColor = KineticLogPage.Lime;
        button.BackgroundColor = selected || today ? Color.FromArgb("#26341F") : Colors.Transparent;
        button.TextColor = monthly && date.Month != anchor.Month ? KineticLogPage.Muted : KineticLogPage.Ink;
        SemanticProperties.SetDescription(button, $"{date:dddd, d MMMM yyyy}, {count} completed {(count == 1 ? "workout" : "workouts")}{(selected ? ", selected" : today ? ", today" : "")}");
        var dot = new Microsoft.Maui.Controls.Shapes.Ellipse
        {
            WidthRequest = 6, HeightRequest = 6, HorizontalOptions = LayoutOptions.Center,
            Fill = new SolidColorBrush(count > 0 ? KineticLogPage.Lime : Color.FromArgb("#485464"))
        };
        AutomationProperties.SetIsInAccessibleTree(dot, false);
        return new VerticalStackLayout { Spacing = 4, Children = { button, dot } };
    }

    private static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static Grid DateGrid()
    {
        var grid = new Grid { ColumnSpacing = 2, RowSpacing = 4 };
        for (var column = 0; column < 7; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        return grid;
    }

    private static Label Caption(string value) => new() { Text = value, FontSize = 12, TextColor = KineticLogPage.Muted };

    private static Border Badge(string value, string background, string foreground) => new()
    {
        HorizontalOptions = LayoutOptions.Start, Padding = new Thickness(7, 3),
        StrokeThickness = 0, BackgroundColor = Color.FromArgb(background),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        Content = new Label { Text = value, FontSize = 11, TextColor = Color.FromArgb(foreground) }
    };

    private static Border HistoryPanel(View content) => new()
    {
        Padding = 10, BackgroundColor = Color.FromArgb("#171F2A"), Stroke = KineticLogPage.Line,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }, Content = content
    };

    private static bool IsRecoverable(Exception error) =>
        error is System.Text.Json.JsonException or OperationCanceledException ||
        error is HttpRequestException http && http.StatusCode != System.Net.HttpStatusCode.Unauthorized;

    internal static string FormatSetCount(int count) => $"{count} {(count == 1 ? "set" : "sets")}";
}


internal sealed class WorkoutHistoryDetailPage : MemberContentPage
{
    private static readonly Color Surface = Color.FromArgb("#151D27");
    private readonly Func<Task> load;

    public WorkoutHistoryDetailPage(MemberTrainingApi api, Guid id, ExerciseAnalyticsScope? scope = null) : base("Workout summary")
    {
        Body.Children.RemoveAt(0);
        Body.Padding = new Thickness(16, 12, 16, 20);
        var refresh = new ToolbarItem { Text = "Refresh summary", IconImageSource = WorkoutIcon.Image("↻", primary: true) };
        if (refresh.IconImageSource is FontImageSource icon) icon.Color = KineticLogPage.Cyan;
        load = LoadAsync;
        refresh.Clicked += async (_, _) => await LoadAsync();
        ToolbarItems.Add(refresh);
        AddResults();

        Task LoadAsync() => RunAsync(async () =>
        {
            var settings = await api.ReadSettingsAsync();
            var route = $"{MemberTrainingApi.SessionsPath}/{id}";
            var summary = await api.ReadCachedWorkoutAsync<WorkoutSessionSummaryResponse>($"{route}/summary");
            var detail = await api.ReadCachedWorkoutAsync<WorkoutSessionDetailResponse>(route);
            var pending = (await api.PendingHistoryChangesAsync()).FirstOrDefault(change => change.SessionId == id);
            var session = detail.Session;
            Results.Children.Clear();

            var title = Heading(summary.WorkoutDayName, 25);
            title.TextColor = KineticLogPage.Ink;
            var date = Caption($"▦  {summary.WorkoutDate:d MMM yyyy}");
            var banner = Panel(title, WorkoutIcon.Header(date, StatusBadge(summary.Status, session: true)));
            banner.Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb("#171F29"), 0), new(Color.FromArgb("#24303E"), 1)
            }, new Point(0, 0), new Point(1, 0));
            Results.Add(banner);
            if (pending is not null)
                Results.Add(Caption(pending.IsDelete ? "Workout deletion pending sync." : "Duration correction pending sync."));
            else if (session.Status == "Completed" && session.WorkoutPlanId is null && session.HealthSource is null &&
                detail.Exercises.All(exercise => exercise.ImportedHealthSource is null))
                Results.Add(TextAction("Delete manual workout", async () =>
                {
                    if (!await DisplayAlertAsync("Delete manual workout?", "This removes the workout and its sets from history.", "Delete", "Keep")) return;
                    await RunAsync(async () =>
                    {
                        var synced = await api.QueueHistoryChangeAsync(new OfflineWorkoutChange(id, session.RowVersion));
                        if (synced) await Navigation.PopAsync();
                        else Results.Add(Caption("Workout deletion pending sync."));
                    }, "Could not delete the manual workout.");
                }));

            var completion = summary.TotalExercises > 0 ? (float)summary.CompletedExercises / summary.TotalExercises : 0f;
            var exerciseMetric = Metric($"{summary.CompletedExercises} of {summary.TotalExercises}", "exercises completed", KineticLogPage.Cyan,
                new CompletionRing(completion));
            var volumeMetric = Metric($"{settings.DisplayWeight(summary.TotalVolumeKg):N1} {settings.WeightUnit}",
                $"volume · {WorkoutHistoryPage.FormatSetCount(summary.CompletedSets)}", KineticLogPage.Lime, new WeightIcon());
            Results.Add(FilledControl.Columns(exerciseMetric, volumeMetric));

            if (session.HealthSource is { } source)
            {
                var imported = new List<string> { $"Imported from {source}" };
                if (session.TotalDurationSeconds is int duration) imported.Add(settings.FormatTimer(duration));
                if (session.HealthDistanceMeters is decimal distance) imported.Add(settings.FormatDistance(distance));
                Results.Add(Panel(Caption(string.Join(" · ", imported))));
            }
            else if (session.IncludesSyncedWorkout)
                Results.Add(Caption("Includes synced exercises"));

            if (session.CanExportToHealth)
            {
                var export = AppControls.Action($"Export to {ConnectedWorkoutsPage.HealthPlatform}", () => RunAsync(async () =>
                {
                    var result = await api.HealthWorkoutSync.ExportAsync(session, requestPermission: true);
                    await DisplayAlertAsync("Workout export", result, "OK");
                }, "Could not export the workout. Check your health permissions and try again."));
                export.ImageSource = new FontImageSource { Glyph = "♡", Color = KineticLogPage.Canvas, Size = 19 };
                export.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 8);
                export.CornerRadius = 25;
                export.MinimumHeightRequest = 48;
                Results.Add(export);
            }

            if (detail.Exercises.Count > 0)
                Results.Add(Heading($"Exercises ({detail.Exercises.Count})", 17));

            foreach (var exercise in detail.Exercises.OrderBy(item => item.ExerciseOrder))
            {
                var identity = new VerticalStackLayout
                {
                    Spacing = 6, VerticalOptions = LayoutOptions.Center,
                    Children = { Heading(exercise.ExerciseName, 19), StatusBadge(exercise.Status) }
                };
                var rows = new List<View> { WorkoutThumbnail.HistorySlot(exercise.ImageUrl, identity) };
                if (exercise.ImportedHealthSource is { } exerciseSource)
                    rows.Add(Caption($"Synced from {exerciseSource}"));
                if (exercise.ExerciseId != Guid.Empty)
                {
                    var analytics = AppControls.Action("Exercise analytics", () => Navigation.PushAsync(new ExerciseAnalyticsPage(api,
                        settings, exercise.ExerciseId, exercise.ExerciseName, scope ?? new(), exercise, session)), primary: false);
                    analytics.ImageSource = new FontImageSource { Glyph = "↗", Color = KineticLogPage.Cyan, Size = 16 };
                    analytics.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 7);
                    analytics.BackgroundColor = Color.FromArgb("#1D2836");
                    rows.Add(analytics);
                }

                foreach (var set in exercise.Sets.OrderBy(item => item.SetNumber))
                {
                    if (rows.LastOrDefault() is Grid { StyleId: "WorkoutSummarySet" })
                        rows.Add(new BoxView { HeightRequest = 1, Color = KineticLogPage.Line });
                    var description = Caption("");
                    description.FormattedText = new FormattedString();
                    description.FormattedText.Spans.Add(new Span { Text = StatusLabel(set.Status), TextColor = StatusColors(set.Status).Ink });
                    if (set.ActualWeightKg is decimal kg) AddMeasurement(settings.FormatWeight(kg), KineticLogPage.Cyan);
                    if (set.ActualReps is int reps) AddMeasurement($"{reps} reps", KineticLogPage.Ink);
                    if (set.ActualDistanceMeters is decimal distance) AddMeasurement(settings.FormatDistance(distance), KineticLogPage.Ink);
                    if (set.ActualDurationSeconds is int seconds) AddMeasurement(settings.FormatTimer(seconds), KineticLogPage.Ink);

                    var row = new Grid
                    {
                        StyleId = "WorkoutSummarySet", ColumnSpacing = 7, MinimumHeightRequest = 40,
                        ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
                    };
                    row.Add(Chip($"Set {set.SetNumber}", Color.FromArgb("#25303E"), KineticLogPage.Ink), 0);
                    row.Add(description, 1);
                    if (pending is null && session.Status == "Completed" && set.Status == "Completed" && exercise.ImportedHealthSource is null)
                    {
                        var edit = WorkoutIcon.Create("✎", $"Edit time for set {set.SetNumber}", () => CorrectDurationAsync(exercise, set, session, settings));
                        edit.WidthRequest = edit.HeightRequest = 44;
                        edit.BackgroundColor = Color.FromArgb("#23303E");
                        row.Add(edit, 2);
                    }
                    rows.Add(row);

                    void AddMeasurement(string value, Color color)
                    {
                        description.FormattedText.Spans.Add(new Span { Text = " · ", TextColor = KineticLogPage.Muted });
                        description.FormattedText.Spans.Add(new Span { Text = value, TextColor = color });
                    }
                }
                Results.Add(Panel(rows.ToArray()));
            }

            if (summary.Improvement is { } improvement)
                Results.Add(Panel(Heading("Personal best", 17), Caption(settings.DescribeImprovement(improvement))));
            if (!string.IsNullOrWhiteSpace(summary.Notes))
                Results.Add(Panel(Heading("Workout notes", 17), Caption(summary.Notes)));
            if (WorkoutRecap.From(detail) is { } recap)
                Results.Add(Panel(Heading("AI workout recap", 17),
                    Caption(recap.Evidence(settings.DisplayWeight, settings.WeightUnit)),
                    new WorkoutAiConsentView(api, session.Id)));

            async Task CorrectDurationAsync(WorkoutSessionExerciseResponse exercise, WorkoutSessionSetResponse set,
                WorkoutSessionResponse current, MemberAppSettings preferences)
            {
                var input = await DisplayPromptAsync("Correct duration", "Enter seconds or a time such as 25:00.",
                    initialValue: set.ActualDurationSeconds is int seconds ? preferences.FormatDurationInput(seconds) : null, maxLength: 12);
                if (input is null) return;
                if (!FitnessPlatform.Contracts.Exercises.ExerciseLoggingDefaults.TryParseDuration(input, out var corrected) ||
                    corrected is not int duration || duration < 1)
                {
                    await DisplayAlertAsync("Invalid duration", "Enter a positive duration such as 25:00.", "OK");
                    return;
                }
                var updated = false;
                await RunAsync(async () =>
                {
                    updated = await api.QueueHistoryChangeAsync(new OfflineWorkoutChange(id, current.RowVersion, exercise.Id, set.Id, duration));
                    if (!updated) Results.Add(Caption("Duration correction pending sync."));
                }, "Could not update the duration. Refresh and try again.");
                if (updated) await LoadAsync();
            }
        }, "Could not load the workout summary. Try again.");
    }

    private static Label Caption(string text) => new()
    {
        Text = text, FontSize = 13, TextColor = KineticLogPage.Muted, VerticalOptions = LayoutOptions.Center
    };

    private static Border Panel(params View[] views)
    {
        var card = Card(views);
        card.BackgroundColor = Surface;
        card.Stroke = new SolidColorBrush(KineticLogPage.Line);
        card.Padding = 12;
        return card;
    }

    private static string StatusLabel(string status) => status switch
    {
        "InProgress" => "In progress", "Pending" => "Not started", _ => status
    };

    private static (Color Fill, Color Ink) StatusColors(string status) => status switch
    {
        "Completed" => (Color.FromArgb("#1B3B30"), Color.FromArgb("#81DFA9")),
        "Cancelled" => (Color.FromArgb("#40282B"), Color.FromArgb("#FF9B99")),
        _ => (Color.FromArgb("#273240"), KineticLogPage.Muted)
    };

    private static Border StatusBadge(string status, bool session = false)
    {
        var (fill, ink) = StatusColors(status);
        return session && status == "Completed"
            ? Chip(StatusLabel(status), KineticLogPage.Cyan, KineticLogPage.Canvas)
            : Chip(StatusLabel(status), fill, ink);
    }

    private static Border Chip(string text, Color fill, Color ink) => new()
    {
        HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center, Padding = new Thickness(8, 4),
        BackgroundColor = fill, StrokeThickness = 0,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        Content = new Label { Text = text, TextColor = ink, FontSize = 12, FontAttributes = FontAttributes.Bold }
    };

    private static Border Metric(string value, string caption, Color accent, IDrawable icon)
    {
        var graphic = new GraphicsView { Drawable = icon, WidthRequest = 27, HeightRequest = 27, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(graphic, false);
        var label = Heading(value, 21);
        label.TextColor = accent;
        return Panel(WorkoutIcon.Header(label, graphic), Caption(caption));
    }

    private sealed class CompletionRing(float fraction) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            var size = Math.Min(bounds.Width, bounds.Height) - 6;
            if (size <= 0) return;
            canvas.StrokeSize = 3;
            canvas.StrokeColor = Color.FromArgb("#294150");
            canvas.DrawEllipse(3, 3, size, size);
            canvas.StrokeColor = KineticLogPage.Cyan;
            canvas.StrokeLineCap = LineCap.Round;
            if (fraction >= 1f) canvas.DrawEllipse(3, 3, size, size);
            else if (fraction > 0f) canvas.DrawArc(3, 3, size, size, 90, 90 - fraction * 360, true, false);
        }
    }

    private sealed class WeightIcon : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            var middle = bounds.Center;
            canvas.StrokeColor = KineticLogPage.Lime;
            canvas.StrokeSize = 2;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(middle.X - 11, middle.Y, middle.X + 11, middle.Y);
            foreach (var offset in new[] { -9, -5, 5, 9 })
            {
                var halfHeight = Math.Abs(offset) == 5 ? 8 : 5;
                canvas.DrawLine(middle.X + offset, middle.Y - halfHeight, middle.X + offset, middle.Y + halfHeight);
            }
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Results.Children.Count == 0) await load();
    }
}