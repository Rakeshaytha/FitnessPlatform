using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutPlansPage : ContentPage
{
    private readonly MemberTrainingApi api;
    private readonly MemberTrainingPlan? selectedPlan;
    private readonly VerticalStackLayout content = new() { Padding = 24, Spacing = 14 };
    private bool showSavedPlans;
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
        if (selectedPlan is not null)
            content.Add(Heading(selectedPlan.Name, 28));
        if (selectedPlan is null)
        {
            var tabs = new SegmentedPills(["Discover", "My plans"], async index =>
            {
                if (loading || showSavedPlans == (index == 1)) return;
                showSavedPlans = index == 1;
                await LoadAsync();
            });
            tabs.Select(showSavedPlans ? 1 : 0);
            content.Add(tabs);
            if (!showSavedPlans)
            {
                ShowDiscovery();
                loading = false;
                return;
            }
        }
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
            var signIn = new Button();
            WorkoutIcon.Apply(signIn, "‹", "Back to sign in");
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
        var retry = new Button();
        WorkoutIcon.Apply(retry, "↻", "Try again");
        retry.Clicked += async (_, _) => await LoadAsync();
        content.Add(retry);
    }

    private void ShowDiscovery()
    {
        content.Add(Heading("Popular plans", 22));
        content.Add(BrowseTile.Grid([
            BrowseTile.Create("Home training", BrowseTile.ExercisePhoto("Dumbbell_Floor_Press"), "⌂", () => Navigation.PushAsync(new ApprovedTemplatesPage(api, venue: "Home"))),
            BrowseTile.Create("Gym training", BrowseTile.ExercisePhoto("Dumbbell_Bench_Press"), "▤", () => Navigation.PushAsync(new ApprovedTemplatesPage(api, venue: "Gym"))),
            BrowseTile.Create("Endurance", BrowseTile.ExercisePhoto("Mountain_Climbers"), "↗", () => Navigation.PushAsync(new ApprovedTemplatesPage(api, focus: "Endurance"))),
            BrowseTile.Create("Powerlifting", BrowseTile.ExercisePhoto("Barbell_Squat"), "◆", () => Navigation.PushAsync(new ApprovedTemplatesPage(api, focus: "Powerlifting")))
        ]));
        content.Add(Heading("Custom workout plan", 22));
        content.Add(BrowseTile.Create("Build your own plan", null, "+", async () => await Navigation.PushAsync(new CreateTrainingPlanPage(api, await api.ReadSettingsAsync()))));
        content.Add(Heading("Professional assistance", 22));
        content.Add(BrowseTile.Create("Get professional assistance", null, "◎",
            () => Navigation.PushAsync(new TrainerDirectoryPage(api, requestPlan: true))));
    }

    private void ShowPlans(List<MemberTrainingPlan> plans)
    {
        if (plans.Count == 0)
        {
            content.Add(Card(Heading("No saved workout plans yet", 18),
                new Label { Text = "Create a plan or choose an approved template to get started." }));
            return;
        }

        foreach (var plan in plans)
        {
            var open = WorkoutIcon.Create("▤", $"Open {plan.Name}", async () =>
            {
                if (openingPlan)
                    return;

                openingPlan = true;
                try { await Navigation.PushAsync(new WorkoutPlansPage(api, plan)); }
                finally { openingPlan = false; }
            });
            var active = string.Equals(plan.Status, "Active", StringComparison.OrdinalIgnoreCase);
            var metadata = new HorizontalStackLayout { Spacing = 7 };
            if (active)
                metadata.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#163624"), StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                    Padding = new Thickness(8, 3),
                    Content = new Label { Text = "Active", TextColor = KineticLogPage.Green, FontSize = 12, FontAttributes = FontAttributes.Bold }
                });
            metadata.Add(new Label
            {
                Text = active ? $"Starts {plan.StartDate:d MMM yyyy}" : $"{plan.Status} · Starts {plan.StartDate:d MMM yyyy}",
                TextColor = KineticLogPage.Muted, FontSize = 13, VerticalOptions = LayoutOptions.Center
            });
            var planInfo = new VerticalStackLayout { Spacing = 5, Children = { Heading(plan.Name, 20), metadata } };
            content.Add(Card(WorkoutThumbnail.NextTo(plan.ThumbnailUrl, WorkoutIcon.Header(planInfo, open))));
        }
    }

    private async Task ShowDetailsAsync(Guid assignmentId)
    {
        var settings = await api.ReadSettingsAsync();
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

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (assignment.StartDate > today)
            content.Add(new Label { Text = $"Logging opens on {assignment.StartDate:d MMM yyyy}." });
        else if (assignment.EndDate is { } end && end < today)
            content.Add(new Label { Text = $"This plan ended on {end:d MMM yyyy}." });
        var canStart = assignment.StartDate <= today && (assignment.EndDate is null || assignment.EndDate >= today);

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
            if (canStart && !day.IsRestDay && day.Exercises.Count > 0)
                items.Add(WorkoutIcon.Header(dayInfo, WorkoutIcon.Create("▶", $"Log workout for {day.Name}",
                    () => Navigation.PushAsync(new PlanWorkoutPage(api, assignmentId, day.Id)), primary: true)));
            else
                items.Add(dayInfo);

            if (!string.IsNullOrWhiteSpace(day.Description))
                items.Add(new Label { Text = day.Description });

            foreach (var exercise in day.Exercises.OrderBy(exercise => exercise.ExerciseOrder))
            {
                var measurement = exercise.DurationSeconds is > 0
                    ? settings.FormatTimer(exercise.DurationSeconds.Value)
                    : $"{exercise.Reps} reps";
                var target = new Label { FontSize = 13, FormattedText = new FormattedString
                {
                    Spans = { new Span { Text = $"{WorkoutHistoryPage.FormatSetCount(exercise.Sets)} · ", TextColor = KineticLogPage.Muted },
                        new Span { Text = measurement, TextColor = KineticLogPage.Lime } }
                } };
                var nameAndTarget = new VerticalStackLayout
                {
                    Spacing = 2,
                    Children = { Heading(exercise.ExerciseName, 15), target }
                };
                items.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#303848") });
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
            var tile = Card(new Label { Text = item.Item1, TextColor = column == 0 ? KineticLogPage.Ink : KineticLogPage.Lime, FontSize = 16, FontAttributes = FontAttributes.Bold },
                new Label { Text = item.Item2, TextColor = Color.FromArgb("#A3AEC0"), FontSize = 11 });
            tile.Padding = 8;
            tile.BackgroundColor = Color.FromArgb("#1F2430");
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
