using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutHistoryPage(MemberTrainingApi api) : MemberContentPage("Workout history")
{
    private bool initialized;
    private readonly DatePicker fromDate = new() { Date = null };
    private readonly DatePicker toDate = new() { Date = null };
    private readonly Picker statusFilter = new()
    {
        Title = "Workout status",
        ItemsSource = new[] { "All workouts", "Completed", "Cancelled" },
        SelectedIndex = 0
    };

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (initialized)
        {
            await LoadAsync(1);
            return;
        }
        initialized = true;
        Body.Add(statusFilter);
        Body.Add(Text("From date (optional)"));
        Body.Add(fromDate);
        Body.Add(Text("To date (optional)"));
        Body.Add(toDate);
        Body.Add(Action("Apply filter", () => LoadAsync(1)));
        AddResults();
        await LoadAsync(1);
    }

    private Task LoadAsync(int page, string? appliedQuery = null) => RunAsync(async () =>
    {
        var query = appliedQuery;
        if (query is null)
        {
            if (fromDate.Date > toDate.Date)
            {
                Results.Children.Clear();
                Results.Add(Text("Choose an end date on or after the start date."));
                return;
            }
            query = statusFilter.SelectedIndex <= 0 ? "" : $"&status={Uri.EscapeDataString(statusFilter.SelectedItem?.ToString() ?? "")}";
            if (fromDate.Date is DateTime from)
                query += $"&fromDate={from:yyyy-MM-dd}";
            if (toDate.Date is DateTime to)
                query += $"&toDate={to:yyyy-MM-dd}";
        }
        var result = await api.GetAsync<WorkoutSessionHistoryResponse>(
            $"{MemberTrainingApi.SessionsPath}/history?pageNumber={page}&pageSize=15{query}");
        Results.Children.Clear();
        if (result.Sessions.Count == 0)
            Results.Add(Text("No workouts match this filter."));
        foreach (var month in result.Sessions.GroupBy(session => (session.WorkoutDate.Year, session.WorkoutDate.Month)))
        {
            var monthStart = new DateOnly(month.Key.Year, month.Key.Month, 1);
            Results.Add(Heading(monthStart.ToString("MMMM yyyy"), 22));
            foreach (var day in month.GroupBy(session => session.WorkoutDate))
            {
                Results.Add(Heading(day.Key.ToString("dddd, d MMMM"), 16));
                foreach (var session in day)
                {
                    Results.Add(Card(Heading(session.WorkoutDayName),
                        Text(session.WorkoutPlanId.HasValue ? $"{session.WorkoutPlanName} · {session.Status}" : $"Standalone exercise · {session.Status}"),
                        MemberNavigationTile.Create("›", "View summary", () => Navigation.PushAsync(new WorkoutHistoryDetailPage(api, session.Id)))));
                }
            }
        }
        if (result.HasPreviousPage)
            Results.Add(Action("Previous page", () => LoadAsync(page - 1, query)));
        if (result.HasNextPage)
            Results.Add(Action("Next page", () => LoadAsync(page + 1, query)));
    }, "Could not load workout history. Try applying the filter again.");
}

internal sealed class WorkoutHistoryDetailPage : MemberContentPage
{
    public WorkoutHistoryDetailPage(MemberTrainingApi api, Guid id) : base("Workout summary")
    {
        Body.Add(Action("Refresh summary", LoadAsync));
        AddResults();

        Task LoadAsync() => RunAsync(async () =>
        {
            var settings = await api.ReadSettingsAsync();
            var route = $"{MemberTrainingApi.SessionsPath}/{id}";
            var summary = await api.GetAsync<WorkoutSessionSummaryResponse>($"{route}/summary");
            var detail = await api.GetAsync<WorkoutSessionDetailResponse>(route);
            Results.Children.Clear();
            Results.Add(Card(Heading(summary.WorkoutDayName),
                Text($"{summary.WorkoutDate:d MMM yyyy} · {summary.Status}"),
                Text($"{summary.CompletedExercises} of {summary.TotalExercises} exercises completed"),
                Text($"{summary.CompletedSets} completed sets · {settings.DisplayWeight(summary.TotalVolumeKg):N1} {settings.WeightUnit} total volume")));
            if (!string.IsNullOrWhiteSpace(summary.Notes))
                Results.Add(Card(Heading("Workout notes"), Text(summary.Notes)));
            foreach (var exercise in detail.Exercises.OrderBy(item => item.ExerciseOrder))
            {
                var items = new List<View> { Heading(exercise.ExerciseName), Text(exercise.Status) };
                foreach (var set in exercise.Sets.OrderBy(item => item.SetNumber))
                {
                    var values = new List<string> { $"Set {set.SetNumber}", set.Status };
                    if (set.ActualReps is int reps) values.Add($"{reps} reps");
                    if (set.ActualWeightKg is decimal kg) values.Add($"{settings.DisplayWeight(kg):0.###} {settings.WeightUnit}");
                    if (set.ActualDistanceMeters is decimal distance) values.Add($"{settings.DisplayDistance(distance):0.######} {settings.DistanceUnit}");
                    if (set.ActualDurationSeconds is int seconds) values.Add($"{seconds} sec");
                    items.Add(Text(string.Join(" · ", values)));
                }
                Results.Add(Card(items.ToArray()));
            }
        }, "Could not load the workout summary. Try again.");
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (Results.Children.Count == 0 && Body.Children[1] is Button refresh)
            refresh.SendClicked();
    }
}
