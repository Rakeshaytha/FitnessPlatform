using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutSchedulePage(MemberTrainingApi api, Guid assignmentId) : MemberContentPage("Training schedule")
{
    private string Route => $"{MemberTrainingApi.PlansPath}/training/{assignmentId}/schedule";
    private readonly VerticalStackLayout content = new() { Spacing = 10 };

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (!Body.Children.Contains(content))
        {
            Body.Add(content);
            AddResults();
        }
        await RunAsync(LoadAsync, "Could not load the training schedule.");
    }

    private async Task LoadAsync()
    {
        var schedule = await api.GetAsync<WorkoutScheduleView>(Route);
        content.Children.Clear();
        if (!schedule.Policy.Enabled)
        {
            content.Add(Text("Workout scheduling is unavailable."));
            return;
        }

        if (schedule.TrainingDays.Length == 0)
        {
            if (schedule.SuggestedDays.Length == 0)
            {
                content.Add(Text("This plan needs between one and seven training days to use a weekly schedule."));
                return;
            }

            if (schedule.Policy.AllowSuggested)
            {
                content.Add(Text($"Suggested weekdays · {string.Join(", ", schedule.SuggestedDays)}"));
                content.Add(AppControls.Action("Use Suggested Weekdays", () => SaveDaysAsync(true, []), primary: false));
            }
            if (schedule.Policy.AllowManual)
            {
                content.Add(Heading($"Choose {schedule.SuggestedDays.Length} training weekdays"));
                var selectedDays = schedule.Policy.AllowSuggested
                    ? schedule.SuggestedDays.ToHashSet()
                    : new HashSet<DayOfWeek>();
                var weekdays = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
                weekdays.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                weekdays.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var days = Enum.GetValues<DayOfWeek>();
                for (var index = 0; index < days.Length; index++)
                {
                    var day = days[index];
                    if (index % 2 == 0) weekdays.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    var tile = new Button();
                    tile.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 6);
                    void Refresh()
                    {
                        var selected = selectedDays.Contains(day);
                        AppControls.StyleTile(tile, day.ToString(), selected);
                        tile.ImageSource = selected ? ImageSource.FromFile("weekday_dumbbell.png") : null;
                    }
                    Refresh();
                    tile.Clicked += (_, _) =>
                    {
                        if (!selectedDays.Add(day)) selectedDays.Remove(day);
                        Refresh();
                    };
                    weekdays.Add(tile, index % 2, index / 2);
                }
                content.Add(weekdays);
                content.Add(Action("Save Training Schedule", async () =>
                {
                    var selected = days.Where(selectedDays.Contains).ToArray();
                    if (selected.Length != schedule.SuggestedDays.Length)
                    {
                        await DisplayAlertAsync("Training weekdays", $"Choose {schedule.SuggestedDays.Length} days.", "OK");
                        return;
                    }
                    await SaveDaysAsync(false, selected);
                }));
            }
            return;
        }

        content.Add(Text(string.Join(", ", schedule.TrainingDays)));
        foreach (var workout in schedule.Workouts)
        {
            var rows = new List<View> { Heading(workout.Name), Text($"{workout.Date:ddd, d MMM} · {workout.Status}") };
            if (workout.Date != workout.OriginalDate) rows.Add(Text($"Moved from {workout.OriginalDate:d MMM}"));
            if (workout.Status == "Scheduled" && workout.Date == schedule.Today)
                rows.Add(Action("Start workout", () => Navigation.PushAsync(new PlanWorkoutPage(api, assignmentId, workout.DayId))));
            if (workout.Status != "Completed" && schedule.Today <= schedule.EndDate)
            {
                var date = new AppDateField { Title = "New workout date", MinimumDate = schedule.Today.ToDateTime(TimeOnly.MinValue),
                    MaximumDate = schedule.EndDate.ToDateTime(TimeOnly.MinValue),
                    Date = (workout.Date < schedule.Today ? schedule.Today : workout.Date).ToDateTime(TimeOnly.MinValue) };
                SemanticProperties.SetDescription(date, $"New date for {workout.Name}");
                rows.Add(date);
                rows.Add(Action("Move workout", () => RunAsync(async () =>
                {
                    if (date.Date is not DateTime selected) return;
                    await api.PostAsync(Route + "/move", new MoveWorkoutDay(workout.DayId, workout.OriginalDate, DateOnly.FromDateTime(selected)));
                    await LoadAsync();
                }, "Could not move the workout. Check that the date is free and inside the plan.")));
            }
            content.Add(Card(rows.ToArray()));
        }
    }

    private Task SaveDaysAsync(bool suggested, DayOfWeek[] days) => RunAsync(async () =>
    {
        await api.PutAsync(Route, new WorkoutScheduleSetup(suggested, days, TimeZoneInfo.Local.Id));
        await LoadAsync();
    }, "Could not save training weekdays.");
}
