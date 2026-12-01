using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutPlansPage : ContentPage
{
    private readonly MemberTrainingApi api;
    private readonly MemberTrainingPlan? selectedPlan;
    private readonly VerticalStackLayout content = new() { Padding = 24, Spacing = 14 };
    private bool loading;
    private bool loaded;
    private bool openingPlan;

    public WorkoutPlansPage(MemberTrainingApi api, MemberTrainingPlan? selectedPlan = null)
    {
        this.api = api;
        this.selectedPlan = selectedPlan;
        Title = selectedPlan is null ? "Workout plans" : "Plan details";
        Content = new ScrollView { Content = content };
        if (selectedPlan is null)
        {
            var refresh = new ToolbarItem { Text = "Refresh", IconImageSource = new FontImageSource { Glyph = "↻", Color = Colors.White, Size = 24 } };
            refresh.Clicked += async (_, _) => await LoadAsync();
            ToolbarItems.Add(refresh);
        }
        else
        {
            var records = new ToolbarItem { Text = "Plan personal records", IconImageSource = WorkoutIcon.Image("↗", primary: true) };
            records.Clicked += async (_, _) =>
            {
                if (openingPlan) return;
                openingPlan = true;
                try { await Navigation.PushAsync(new PersonalRecordsPage(api, selectedPlan.AssignmentId, selectedPlan.Name)); }
                finally { openingPlan = false; }
            };
            ToolbarItems.Add(records);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (selectedPlan is null || !loaded)
            await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (loading)
            return;

        loading = true;
        content.Children.Clear();
        content.Add(Heading(selectedPlan?.Name ?? "My workout plans", 28));
        var indicator = new ActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Start };
        var status = new Label { Text = "Loading workout plans…" };
        content.Add(indicator);
        content.Add(status);

        try
        {
            if (selectedPlan is null)
                ShowPlans(await api.ListAsync());
            else
                await ShowDetailsAsync(selectedPlan.AssignmentId);

            loaded = true;
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            content.Add(new Label { Text = "Sign in again to view your workout plans." });
            var signIn = new Button { Text = "Back to sign in" };
            signIn.Clicked += (_, _) =>
            {
                SecureStorage.Default.Remove(MainPage.MemberTokenKey);
                Window.Page = new MainPage();
            };
            content.Add(signIn);
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound && selectedPlan is null)
        {
            content.Add(new Label { Text = "Finish setting up your member profile in RepPath on the web, then try again." });
            AddRetry();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            content.Add(new Label { Text = "Could not load workout plans. Try again." });
            AddRetry();
        }
        finally
        {
            content.Remove(indicator);
            content.Remove(status);
            loading = false;
        }
    }

    private void AddRetry()
    {
        var retry = new Button { Text = "Try again" };
        retry.Clicked += async (_, _) => await LoadAsync();
        content.Add(retry);
    }

    private void ShowPlans(List<MemberTrainingPlan> plans)
    {
        content.Add(MemberNavigationTile.Create("＋", "Create workout plan", () => Navigation.PushAsync(new PlanJourneyPage(api))));
        if (plans.Count == 0)
        {
            content.Add(Card(Heading("No saved workout plans yet", 18),
                new Label { Text = "Create a plan or choose an approved template to get started." }));
            return;
        }

        foreach (var plan in plans)
        {
            var open = MemberNavigationTile.Create("›", "Open plan", async () =>
            {
                if (openingPlan)
                    return;

                openingPlan = true;
                try { await Navigation.PushAsync(new WorkoutPlansPage(api, plan)); }
                finally { openingPlan = false; }
            });
            SemanticProperties.SetDescription(open, $"Open {plan.Name}");
            content.Add(Card(Heading(plan.Name, 20),
                new Label { Text = $"{plan.Status} · Starts {plan.StartDate:d MMM yyyy}" }, open));
        }
    }

    private async Task ShowDetailsAsync(Guid assignmentId)
    {
        var plan = await api.GetAsync(assignmentId);
        var assignment = plan.Assignment;
        var overview = new List<View>
        {
            Heading("Plan overview", 17),
            PlanMetrics(assignment.TrainingLocation, assignment.DaysPerWeek, assignment.DurationWeeks)
        };
        if (!string.IsNullOrWhiteSpace(assignment.Description))
            overview.Add(new Label { Text = assignment.Description, Margin = new Thickness(0, 6, 0, 0) });
        content.Add(Card(overview.ToArray()));
        var schedule = await api.GetOptionalAsync<WorkoutScheduleView>($"{MemberTrainingApi.PlansPath}/training/{assignmentId}/schedule");
        if (schedule?.Policy.Enabled == true)
            content.Add(MemberNavigationTile.Create("▦", "Training schedule", () => Navigation.PushAsync(new WorkoutSchedulePage(api, assignmentId))));

        content.Add(Heading("Training days", 22));
        if (plan.Days.Count == 0)
            content.Add(new Label { Text = "This plan has no scheduled days." });

        foreach (var day in plan.Days.OrderBy(day => day.DayNumber))
        {
            var items = new List<View>();
            var dayInfo = new VerticalStackLayout
            {
                Spacing = 3,
                Children =
                {
                    new Label { Text = $"Day {day.DayNumber}", FontSize = 13 },
                    Heading(day.Name, 19),
                    new Label { Text = day.IsRestDay ? "Rest day" : $"{day.Exercises.Count} exercises", FontSize = 13 }
                }
            };
            if (!day.IsRestDay && day.Exercises.Count > 0)
                items.Add(WorkoutIcon.Header(dayInfo, WorkoutIcon.Create("▶", $"Log workout for {day.Name}",
                    () => Navigation.PushAsync(new PlanWorkoutPage(api, assignmentId, day.Id)), primary: true)));
            else
                items.Add(dayInfo);

            if (!string.IsNullOrWhiteSpace(day.Description))
                items.Add(new Label { Text = day.Description });

            foreach (var exercise in day.Exercises.OrderBy(exercise => exercise.ExerciseOrder))
            {
                var target = exercise.DurationSeconds is > 0
                    ? $"{exercise.Sets} sets · {exercise.DurationSeconds} sec"
                    : $"{exercise.Sets} sets · {exercise.Reps} reps";
                var nameAndTarget = new VerticalStackLayout
                {
                    Spacing = 2,
                    Children = { Heading(exercise.ExerciseName, 15), new Label { Text = target, FontSize = 13 } }
                };
                items.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#CBDCEA") });
                items.Add(nameAndTarget);
            }

            content.Add(Card(items.ToArray()));
        }
    }

    private static Grid PlanMetrics(string location, int daysPerWeek, int weeks)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        foreach (var item in new[] { (location, "Location"), (daysPerWeek.ToString(), "Days / week"), ($"{weeks} wk", "Duration") })
        {
            var column = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var tile = Card(new Label { Text = item.Item1, TextColor = Color.FromArgb("#16304B"), FontSize = 16, FontAttributes = FontAttributes.Bold },
                new Label { Text = item.Item2, TextColor = Color.FromArgb("#36516B"), FontSize = 11 });
            tile.Padding = 8;
            tile.BackgroundColor = Color.FromArgb("#EAF3FB");
            tile.StrokeThickness = 0;
            grid.Add(tile, column);
        }
        return grid;
    }

    private static Label Heading(string text, double size) =>
        new() { Text = text, FontSize = size, FontAttributes = FontAttributes.Bold };

    private static Border Card(params View[] views)
    {
        var stack = new VerticalStackLayout { Spacing = 8 };
        foreach (var view in views)
            stack.Add(view);
        return new Border
        {
            Content = stack,
            Padding = 16,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }
        };
    }
}
