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
    private readonly Button retry;
    private DateOnly anchor = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly? selectedDay;
    private bool editingFilters;
    private Dictionary<DateOnly, int> completedDays = [];

    public WorkoutHistoryPage(MemberTrainingApi api) : base("Workout history")
    {
        this.api = api;
        Body.Children.RemoveAt(0);
        Body.Padding = new Thickness(14, 12, 14, 18);
        Body.Add(Card(week));
        monthToggle = TextAction("", async () =>
        {
            calendar.IsVisible = !calendar.IsVisible;
            RenderCalendar();
            if (calendar.IsVisible)
                await RunAsync(RefreshCalendarAsync, "Could not load calendar activity.");
        });
        monthToggle.BackgroundColor = Color.FromArgb("#1F2430");
        monthToggle.TextColor = KineticLogPage.Ink;
        monthToggle.CornerRadius = 20;
        Body.Add(monthToggle);
        Body.Add(calendar);

        var filter = new ToolbarItem { Text = "History filters", IconImageSource = WorkoutIcon.Image("☷", primary: true) };
        filter.Clicked += async (_, _) => await EditFiltersAsync();
        ToolbarItems.Add(filter);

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

    private async Task EditFiltersAsync()
    {
        if (editingFilters) return;
        var status = statusFilter.SelectedIndex;
        var from = fromDate.Date;
        var to = toDate.Date;
        var panel = new VerticalStackLayout { Spacing = 8, Children =
        {
            statusFilter, fromDate, toDate
        } };
        var apply = new Button();
        AppControls.StyleButton(apply, "Apply");
        var reset = AppControls.Action("Reset", () =>
        {
            statusFilter.SelectedIndex = 0;
            fromDate.Date = toDate.Date = null;
            return Task.CompletedTask;
        }, primary: false);
        editingFilters = true;
        var applied = false;
        try { applied = await AppControls.ShowPanelAsync(this, "History filters", panel, apply, reset); }
        finally
        {
            panel.Clear();
            if (!applied)
            {
                statusFilter.SelectedIndex = status;
                fromDate.Date = from;
                toDate.Date = to;
            }
            editingFilters = false;
        }
        if (applied) await SelectDayAsync(null);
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
            try { result = await api.GetAsync<WorkoutSessionHistoryResponse>(route); }
            catch (TaskCanceledException) { result = await api.GetAsync<WorkoutSessionHistoryResponse>(route); }
        }
        catch (Exception error) when (IsRecoverable(error))
        {
            retry.IsVisible = true;
            throw;
        }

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
                Results.Add(Heading(day.Key.ToString("dddd, d MMMM"), 16));
                foreach (var session in day)
                    Results.Add(SessionCard(session));
            }
        }
        if (result.HasPreviousPage)
            Results.Add(Action("Previous page", () => LoadAsync(page - 1, query)));
        if (result.HasNextPage)
            Results.Add(Action("Next page", () => LoadAsync(page + 1, query)));
        if (page == 1) await RefreshCalendarAsync();
    }, "Could not load workout history. Tap Retry history to try again.");

    private View SessionCard(WorkoutSessionResponse session)
    {
        var source = session.HealthSource is { } healthSource ? $" · Imported from {healthSource}" : "";
        var status = Text("");
        status.FormattedText = new FormattedString
        {
            Spans =
            {
                new Span { Text = session.Status, TextColor = session.Status == "Completed" ? Color.FromArgb("#22C55E") : KineticLogPage.Muted },
                new Span { Text = $" · {FormatSetCount(session.CompletedSets)}{source}", TextColor = KineticLogPage.Muted }
            }
        };
        var title = new VerticalStackLayout
        {
            Spacing = 4, VerticalOptions = LayoutOptions.Center,
            Children = { Heading(session.WorkoutDayName, 16),
                Text(session.WorkoutPlanId.HasValue ? session.WorkoutPlanName : "Standalone exercise"), status }
        };
        return Card(WorkoutThumbnail.HistorySlot(session.ThumbnailUrl, WorkoutIcon.Header(title,
            WorkoutIcon.Create("↗", $"View summary for {session.WorkoutDayName}",
                () => Navigation.PushAsync(new WorkoutHistoryDetailPage(api, session.Id))))));
    }

    private async Task RefreshCalendarAsync()
    {
        var start = MondayOf(new DateOnly(anchor.Year, anchor.Month, 1));
        var end = start.AddDays(41);
        var counts = new Dictionary<DateOnly, int>();
        try
        {
            WorkoutSessionHistoryResponse result;
            var page = 1;
            do
            {
                result = await api.GetAsync<WorkoutSessionHistoryResponse>(
                    $"{MemberTrainingApi.SessionsPath}/history?pageNumber={page++}&pageSize=50&status=Completed&fromDate={start:yyyy-MM-dd}&toDate={end:yyyy-MM-dd}");
                foreach (var session in result.Sessions)
                    counts[session.WorkoutDate] = counts.GetValueOrDefault(session.WorkoutDate) + 1;
            } while (result.HasNextPage);
            completedDays = counts;
            RenderCalendar();
        }
        catch (Exception error) when (IsRecoverable(error))
        {
            completedDays.Clear();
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
        var highlight = selected || (monthly && count > 0);
        var caption = monthly ? $"{date.Day}" : date.ToString("ddd")[..1] + $"\n{date.Day}";
        var button = TextAction(caption, () => SelectDayAsync(date));
        button.Padding = 0;
        button.CornerRadius = 14;
        button.MinimumWidthRequest = 0;
        button.MinimumHeightRequest = monthly ? 36 : 46;
        button.FontSize = 13;
        button.BackgroundColor = highlight
            ? KineticLogPage.Lime.WithAlpha(selected ? 1f : count > 1 ? .85f : .60f)
            : Colors.Transparent;
        button.TextColor = highlight ? KineticLogPage.Canvas
            : monthly && date.Month != anchor.Month ? KineticLogPage.Muted : KineticLogPage.Ink;
        SemanticProperties.SetDescription(button, $"{date:dddd, d MMMM yyyy}, {count} completed {(count == 1 ? "workout" : "workouts")}{(selected ? ", selected" : "")}");
        var dot = new BoxView { Color = count > 0 ? KineticLogPage.Lime : Colors.Transparent,
            WidthRequest = 5, HeightRequest = 5, CornerRadius = 3, HorizontalOptions = LayoutOptions.Center };
        return new VerticalStackLayout { Spacing = 2, Children = { button, dot } };
    }

    private static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static Grid DateGrid()
    {
        var grid = new Grid { ColumnSpacing = 2, RowSpacing = 4 };
        for (var column = 0; column < 7; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        return grid;
    }

    private static bool IsRecoverable(Exception error) =>
        error is System.Text.Json.JsonException or OperationCanceledException ||
        error is HttpRequestException http && http.StatusCode != System.Net.HttpStatusCode.Unauthorized;

    internal static string FormatSetCount(int count) => $"{count} {(count == 1 ? "set" : "sets")}";
}


internal sealed class WorkoutHistoryDetailPage : MemberContentPage
{
    private readonly Func<Task> load;

    public WorkoutHistoryDetailPage(MemberTrainingApi api, Guid id) : base("Workout summary")
    {
        Body.Children.RemoveAt(0);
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
            var summary = await api.GetAsync<WorkoutSessionSummaryResponse>($"{route}/summary");
            var detail = await api.GetAsync<WorkoutSessionDetailResponse>(route);
            Results.Children.Clear();
            var title = Heading(summary.WorkoutDayName, 24);
            var date = Text($"{summary.WorkoutDate:d MMM yyyy} · {summary.Status}");
            date.TextColor = KineticLogPage.Muted;
            var header = Card(title, date);
            header.Stroke = new SolidColorBrush(KineticLogPage.Cyan);
            Results.Add(header);
            Results.Add(Card(FilledControl.Columns(
                SummaryMetric($"{summary.CompletedExercises} of {summary.TotalExercises}", "exercises completed", KineticLogPage.Cyan),
                SummaryMetric($"{settings.DisplayWeight(summary.TotalVolumeKg):N1} {settings.WeightUnit}",
                    $"volume · {WorkoutHistoryPage.FormatSetCount(summary.CompletedSets)}", KineticLogPage.Lime))));
            if (detail.Session.HealthSource is { } source)
            {
                Results.Add(Text($"Imported from {source}"));
                if (detail.Session.TotalDurationSeconds is int duration)
                    Results.Add(Text(settings.FormatTimer(duration)));
                if (detail.Session.HealthDistanceMeters is decimal distance)
                    Results.Add(Text(settings.FormatDistance(distance)));
            }
            else if (detail.Session.IncludesSyncedWorkout)
                Results.Add(Text("Includes synced exercises"));

            if (detail.Session.CanExportToHealth)
            {
                var export = TextAction($"Export to {ConnectedWorkoutsPage.HealthPlatform}", () => RunAsync(async () =>
                {
                    var result = await api.HealthWorkoutSync.ExportAsync(detail.Session, requestPermission: true);
                    await DisplayAlertAsync("Workout export", result, "OK");
                }, "Could not export the workout. Check your health permissions and try again."));
                export.HorizontalOptions = LayoutOptions.Fill;
                export.CornerRadius = 26;
                export.MinimumHeightRequest = 52;
                Results.Add(export);
            }
            if (summary.Improvement is { } improvement)
                Results.Add(Card(ExerciseSection.Band("Personal best", "★", progress: true), Text(settings.DescribeImprovement(improvement))));
            if (!string.IsNullOrWhiteSpace(summary.Notes))
                Results.Add(Card(Heading("Workout notes"), Text(summary.Notes)));
            foreach (var exercise in detail.Exercises.OrderBy(item => item.ExerciseOrder))
            {
                var items = new List<View> { WorkoutThumbnail.NextTo(exercise.ImageUrl, Heading(exercise.ExerciseName)), Text(exercise.Status) };
                if (exercise.ImportedHealthSource is { } exerciseSource)
                    items.Add(Text($"Synced from {exerciseSource}"));
                foreach (var set in exercise.Sets.OrderBy(item => item.SetNumber))
                {
                    var values = new List<string> { $"Set {set.SetNumber}", set.Status };
                    if (set.ActualReps is int reps) values.Add($"{reps} reps");
                    if (set.ActualDistanceMeters is decimal distance) values.Add(settings.FormatDistance(distance));
                    if (set.ActualDurationSeconds is int seconds) values.Add(settings.FormatTimer(seconds));
                    var description = Text(string.Join(" · ", values));
                    if (set.ActualWeightKg is decimal kg)
                    {
                        description.FormattedText = new FormattedString
                        {
                            Spans =
                            {
                                new Span { Text = $"Set {set.SetNumber} · {set.Status} · " },
                                new Span { Text = $"{settings.DisplayWeight(kg):0.###} {settings.WeightUnit}",
                                    TextColor = KineticLogPage.Cyan, FontFamily = "monospace" },
                                new Span { Text = string.Concat(values.Skip(2).Select(value => $" · {value}")) }
                            }
                        };
                    }
                    if (detail.Session.Status == "Completed" && set.Status == "Completed" && exercise.ImportedHealthSource is null)
                    {
                        items.Add(WorkoutIcon.Header(description, WorkoutIcon.Create("✎", $"Edit time for set {set.SetNumber}", async () =>
                        {
                            var input = await DisplayPromptAsync("Correct duration", "Enter seconds or a time such as 25:00.",
                                initialValue: set.ActualDurationSeconds is int savedSeconds ? settings.FormatDurationInput(savedSeconds) : null, maxLength: 12);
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
                                await api.PatchAsync<WorkoutSessionDetailResponse>($"{route}/exercises/{exercise.Id}/sets/{set.Id}/duration",
                                    new CorrectCompletedSetDurationRequest(duration, detail.Session.RowVersion));
                                updated = true;
                            }, "Could not update the duration. Refresh and try again.");
                            if (updated) await LoadAsync();
                        })));
                    }
                    else items.Add(description);
                }
                Results.Add(Card(items.ToArray()));
            }
        }, "Could not load the workout summary. Try again.");
    }

    private static View SummaryMetric(string value, string caption, Color accent) =>
        new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = value, TextColor = accent, FontSize = 22, FontAttributes = FontAttributes.Bold },
                new Label { Text = caption, TextColor = accent, FontSize = 13 }
            }
        };

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Results.Children.Count == 0) await load();
    }
}
