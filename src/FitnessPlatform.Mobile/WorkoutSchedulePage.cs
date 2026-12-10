using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutSchedulePage(MemberTrainingApi api, Guid assignmentId, DateOnly planStart) : MemberContentPage("Training schedule")
{
    private string Route => $"{MemberTrainingApi.PlansPath}/training/{assignmentId}/schedule";
    private readonly VerticalStackLayout content = new() { Spacing = 10 };

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (!Body.Children.Contains(content))
        {
            Body.Children.Clear();
            AddResults();
            Body.Add(content);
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

        content.Add(Heading("Training days"));
        var week = new Grid { ColumnSpacing = 3 };
        var monday = (int)DayOfWeek.Monday;
        for (var index = 0; index < 7; index++)
        {
            var day = (DayOfWeek)((monday + index) % 7);
            var trains = schedule.TrainingDays.Contains(day);
            var label = new Label
            {
                Text = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetShortestDayName(day),
                FontSize = 12, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center,
                TextColor = trains ? KineticLogPage.Canvas : KineticLogPage.Muted
            };
            SemanticProperties.SetDescription(label, $"{day}, {(trains ? "training day" : "rest day")}");
            week.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            week.Add(new Border { BackgroundColor = trains ? KineticLogPage.Lime : KineticLogPage.Raised,
                Padding = new Thickness(2, 9), StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 }, Content = label }, index);
        }
        content.Add(week);
        content.Add(Heading("Workout agenda"));

        if (schedule.Workouts.Count == 0)
            content.Add(Text("No workouts in the current schedule window."));
        var earliest = schedule.Today > planStart ? schedule.Today : planStart;
        foreach (var workout in schedule.Workouts)
        {
            var date = new VerticalStackLayout
            {
                WidthRequest = 54, Spacing = 1, VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = workout.Date.ToString("ddd"), FontSize = 12, TextColor = KineticLogPage.Muted,
                        HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = workout.Date.ToString("d"), FontSize = 24, FontAttributes = FontAttributes.Bold,
                        HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = workout.Date.ToString("MMM"), FontSize = 12, TextColor = KineticLogPage.Muted,
                        HorizontalTextAlignment = TextAlignment.Center }
                }
            };
            SemanticProperties.SetDescription(date, workout.Date.ToString("D"));
            var status = new Label { Text = workout.Date == schedule.Today ? $"Today · {workout.Status}" : workout.Status,
                FontSize = 13, TextColor = workout.Status == "Completed" ? KineticLogPage.Green : KineticLogPage.Muted };
            var description = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center,
                Children = { Heading(workout.Name, 17), status } };
            if (workout.Date != workout.OriginalDate)
                description.Add(new Label { Text = $"Moved from {workout.OriginalDate:d MMM}", FontSize = 12,
                    TextColor = KineticLogPage.Muted });
            var row = new Grid { ColumnSpacing = 10, ColumnDefinitions =
                { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            row.Add(date, 0);
            row.Add(description, 1);
            var rows = new List<View> { row };
            if (workout.Status == "Scheduled" && workout.Date == schedule.Today)
                rows.Add(AppControls.Action("Start workout", () => Navigation.PushAsync(new PlanWorkoutPage(api, assignmentId, workout.DayId))));
            if (workout.Status != "Completed" && earliest <= schedule.EndDate)
                rows.Add(AppControls.Action("Reschedule", () => MoveWorkoutAsync(workout, schedule, earliest), primary: false));
            content.Add(Card(rows.ToArray()));
        }
    }

    private async Task MoveWorkoutAsync(ScheduledWorkout workout, WorkoutScheduleView schedule, DateOnly earliest)
    {
        var unavailable = schedule.Workouts.Select(item => item.Date).ToHashSet();
        if (unavailable.Count(date => date >= earliest && date <= schedule.EndDate) >= schedule.EndDate.DayNumber - earliest.DayNumber + 1)
        {
            await DisplayAlertAsync("Reschedule workout", "There are no free training dates left in this plan.", "OK");
            return;
        }

        var chosen = await AppDateField.PickAsync(this, $"Reschedule {workout.Name}", null,
            earliest.ToDateTime(TimeOnly.MinValue), schedule.EndDate.ToDateTime(TimeOnly.MinValue),
            date => !unavailable.Contains(DateOnly.FromDateTime(date)), "Move workout");
        if (chosen is not DateTime selected) return;

        await RunAsync(async () =>
        {
            try
            {
                await api.PostAsync(Route + "/move", new MoveWorkoutDay(workout.DayId, workout.OriginalDate, DateOnly.FromDateTime(selected)));
            }
            catch (WorkoutRequestException error)
            {
                await DisplayAlertAsync("Could not move workout", error.Message, "OK");
                return;
            }
            await LoadAsync();
        }, "Could not move the workout. Check your connection and try again.");
    }

    private Task SaveDaysAsync(bool suggested, DayOfWeek[] days) => RunAsync(async () =>
    {
        await api.PutAsync(Route, new WorkoutScheduleSetup(suggested, days, TimeZoneInfo.Local.Id));
        await LoadAsync();
    }, "Could not save training weekdays.");
}
