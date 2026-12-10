using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class WorkoutPlansPage : ContentPage
{
    private readonly MemberTrainingApi api;
    private readonly MemberTrainingPlan? selectedPlan;
    private readonly VerticalStackLayout content = new() { Padding = 24, Spacing = 14 };
    private enum PlanTab { Discover, Customize, MyPlans }

    private PlanTab selectedTab;
    private string? planName;
    private string? planStatus;
    private List<MemberTrainingPlan> savedPlans = [];
    private const int PlansPageSize = 10;
    private int plansPage = 1;
    private bool loading;
    private bool loaded;
    private bool openingPlan;
    private double? dayScroll;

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
            var support = new ToolbarItem { Text = "Support", IconImageSource = ImageSource.FromFile("member_support.png") };
            support.Clicked += async (_, _) =>
            {
                if (openingPlan) return;
                openingPlan = true;
                try { await Navigation.PushAsync(new MemberSupportPage(api)); }
                finally { openingPlan = false; }
            };
            ToolbarItems.Add(support);
        }
        else
        {
            var records = new ToolbarItem { Text = api.HasActivePlusMembership ? "Plan personal records" : "Plan personal records · Plus", Order = api.HasActivePlusMembership ? ToolbarItemOrder.Primary : ToolbarItemOrder.Secondary, IconImageSource = api.HasActivePlusMembership ? ImageSource.FromFile("plan_milestones.png") : null };
            records.Clicked += async (_, _) =>
            {
                if (openingPlan) return;
                openingPlan = true;
                try { await Navigation.PushAsync(api.HasActivePlusMembership ? new PersonalRecordsPage(api, selectedPlan.AssignmentId, selectedPlan.Name) : new RepPathPlusPage()); }
                finally { openingPlan = false; }
            };
            ToolbarItems.Add(records);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (selectedPlan is null || !loaded)
            await LoadAsync();
        if (dayScroll is double offset && Content is ScrollView scroll)
        {
            dayScroll = null;
            await scroll.ScrollToAsync(scroll.ScrollX, offset, animated: false);
        }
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
            var tabs = new SegmentedPills(["Discover", "Customize Plan", "My Plans"], async index =>
            {
                if (loading || selectedTab == (PlanTab)index) return;
                selectedTab = (PlanTab)index;
                await LoadAsync();
            });
            tabs.Select((int)selectedTab);
            content.Add(tabs);
            if (selectedTab != PlanTab.MyPlans)
            {
                try
                {
                    if (selectedTab == PlanTab.Discover) await ShowDiscoveryAsync();
                    else ShowCustomizePlan();
                }
                finally { loading = false; }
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
                ShowPlans(savedPlans = await api.ListAsync());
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
                MainPage.ClearMemberSession();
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

    private async Task ShowDiscoveryAsync()
    {
        content.Add(Heading("Popular plans", 22));
        content.Add(new Label { Text = "Choose your training style", TextColor = KineticLogPage.Muted });
        var indicator = new ActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Center };
        content.Add(indicator);
        try
        {
            var catalog = await api.GetAsync<List<MemberPlanCategory>>($"{MemberTrainingApi.PlansPath}/categories");
            if (catalog.Count == 0)
            {
                content.Add(Card(MemberContentPage.Text("No published plans are available yet.")));
                return;
            }

            var ordered = catalog.OrderBy(category => DiscoveryOrder(category.Name))
                .ThenBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            content.Add(BrowseTile.FeatureGrid(this, ordered.Select(category =>
                (category.Name, category.WorkoutType, category.PlanCount, (Func<Task>)(() =>
                    Navigation.PushAsync(new ApprovedTemplatesPage(api,
                        focus: category.TrainingLocation is null && category.WorkoutType is null ? category.Name : null,
                        venue: category.TrainingLocation, workoutType: category.WorkoutType))))).ToArray()));
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            content.Add(MemberContentPage.Text("Could not load plan categories. Try again."));
            AddRetry();
        }
        finally { content.Remove(indicator); }
    }

    private static int DiscoveryOrder(string name) => name.Trim().ToLowerInvariant() switch
    {
        "home training" => 0,
        "gym training" => 1,
        "endurance" or "endurance training" => 2,
        "powerlifting" => 3,
        "outdoor training" or "outdoors training" => 4,
        "cardio" => 5,
        "mobility & rehab" => 6,
        "strength" or "strength & hypertrophy" => 7,
        _ => 8
    };
    private void ShowCustomizePlan()
    {
        content.Add(Heading("Build your own plan", 24));
        content.Add(new Label { Text = "Choose your training days, exercises, and targets.", TextColor = KineticLogPage.Muted });
        content.Add(FilledControl.Columns(
            PreviewStep("▤", "1. Create plan"),
            PreviewStep("Ⅱ", "2. Pick exercises"),
            PreviewStep("◎", "3. Set targets")));

        var badge = new Border
        {
            BackgroundColor = Color.FromArgb("#17303D"), StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(9, 4), HorizontalOptions = LayoutOptions.Start,
            Content = new Label { Text = "Sample preview", FontSize = 12, TextColor = KineticLogPage.Cyan,
                FontAttributes = FontAttributes.Bold }
        };
        content.Add(Card(badge,
            Heading("Upper / Lower Strength Split", 20),
            Heading("Day 1 · Chest & Back", 16),
            new Label { Text = "2 exercises · 7 total sets", FontSize = 13, TextColor = KineticLogPage.Muted },
            SampleExercise("Barbell Bench Press", "Chest", "4 sets × 8 reps", "/exercise-media/barbell-bench-press-medium-grip-start.jpg"),
            SampleExercise("Lat Pulldown", "Back", "3 sets × 10 reps", "/exercise-media/wide-grip-lat-pulldown-start.jpg")));

        var create = AppControls.Action("Create workout plan",
            async () => await Navigation.PushAsync(new CreateTrainingPlanPage(api, await api.ReadSettingsAsync())));
        create.ImageSource = new FontImageSource { Glyph = "→", Color = KineticLogPage.Canvas, Size = 19 };
        create.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 8);
        content.Add(create);
    }

    private static View PreviewStep(string icon, string label) => new VerticalStackLayout
    {
        Padding = new Thickness(2, 6), Spacing = 4, Children =
        {
            new Label { Text = icon, FontSize = 22, TextColor = KineticLogPage.Lime,
                HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = label, FontSize = 12, TextColor = KineticLogPage.Muted,
                HorizontalTextAlignment = TextAlignment.Center }
        }
    };

    private static View SampleExercise(string name, string muscle, string targets, string image)
    {
        var thumbnail = new Border
        {
            WidthRequest = 46, HeightRequest = 46, StrokeThickness = 0, BackgroundColor = KineticLogPage.Raised,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 },
            Content = new Image { Source = MemberPhotoPicker.PhotoSource(image), Aspect = Aspect.AspectFill }
        };
        AutomationProperties.SetExcludedWithChildren(thumbnail, true);
        var info = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center, Children =
        {
            Heading(name, 14), new Label { Text = muscle, FontSize = 12, TextColor = KineticLogPage.Muted }
        } };
        var row = new Grid
        {
            Padding = new Thickness(0, 4), ColumnSpacing = 8,
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
        };
        row.Add(thumbnail, 0);
        row.Add(info, 1);
        row.Add(new Label { Text = targets, FontSize = 12, FontAttributes = FontAttributes.Bold,
            TextColor = KineticLogPage.Lime, VerticalOptions = LayoutOptions.Center }, 2);
        return row;
    }

    private async Task EditPlanFiltersAsync()
    {
        var statuses = new[] { "All statuses" }.Concat(savedPlans.Select(plan => plan.Status)
            .Where(status => !string.IsNullOrWhiteSpace(status)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(status => status)).ToArray();
        var names = new[] { "All plans" }.Concat(savedPlans.Select(plan => plan.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name)).ToArray();
        var namePicker = new AppSelectionField
        {
            Title = "Plan name", ItemsSource = names, SelectedIndex = Math.Max(0,
                Array.FindIndex(names, name => string.Equals(name, planName, StringComparison.OrdinalIgnoreCase)))
        };
        var status = new AppSelectionField { Title = "Plan status", ItemsSource = statuses,
            SelectedIndex = Math.Max(0, Array.IndexOf(statuses, planStatus)) };
        var fields = new VerticalStackLayout { Spacing = 12, Children =
        {
            FilterControls.Field("Plan name", namePicker),
            FilterControls.Field("Status", FilterControls.ChoicePills(status, statuses, wrap: true))
        } };
        var reset = AppControls.Action("Reset", () =>
        {
            namePicker.SelectedIndex = 0;
            status.SelectedIndex = 0;
            return Task.CompletedTask;
        }, primary: false);
        if (!await FilterControls.ShowAsync(this, "Plan filters", fields, reset)) return;
        plansPage = 1;
        planName = namePicker.SelectedIndex > 0 ? namePicker.SelectedItem as string : null;
        planStatus = status.SelectedIndex > 0 ? status.SelectedItem as string : null;
        await LoadAsync();
    }

    private void ShowPlans(List<MemberTrainingPlan> plans)
    {
        if (plans.Count == 0)
        {
            content.Add(Card(Heading("No saved workout plans yet", 18),
                new Label { Text = "Create a plan or choose an approved template to get started." }));
            return;
        }

        content.Add(FilterControls.Trigger(EditPlanFiltersAsync));
        var chips = FilterControls.ChipRow();
        FilterControls.ShowChips(chips, planName, planStatus);
        content.Add(chips);
        var matching = plans.Where(plan => (planName is null || string.Equals(plan.Name, planName, StringComparison.OrdinalIgnoreCase)) &&
            (planStatus is null || string.Equals(plan.Status, planStatus, StringComparison.OrdinalIgnoreCase))).ToList();
        if (matching.Count == 0)
            content.Add(new Label { Text = "No saved workout plans matched your filters." });

        var total = (int)Math.Ceiling((double)matching.Count / PlansPageSize);
        plansPage = Math.Clamp(plansPage, 1, Math.Max(1, total));
        var pageItems = matching.Skip((plansPage - 1) * PlansPageSize).Take(PlansPageSize).ToList();
        foreach (var plan in pageItems)
        {
            content.Add(WorkoutPlanCard.Create(plan.Name, plan.ThumbnailUrl, plan.DaysPerWeek, plan.DurationWeeks,
                plan.TrainingLocation, plan.Tags, "Open plan", async () =>
                {
                    if (openingPlan) return;
                    openingPlan = true;
                    try { await Navigation.PushAsync(new WorkoutPlansPage(api, plan)); }
                    finally { openingPlan = false; }
                }, plan.Status, plan.StartDate, plan.CompletedTrainingDays));
        }
        if (total > 1)
            content.Add(MemberPager.Create(plansPage, total, async target =>
            {
                plansPage = target;
                await LoadAsync();
                await MemberPager.ScrollToAsync(this, content);
            }, pageItems.Count, matching.Count));
    }

    private void ShowOfflinePlan(OfflineTrainingPlan plan)
    {
        content.Add(Card(Heading(plan.Name, 22), new Label { Text = "Saved plan · Offline" }));
        foreach (var day in plan.Days)
        {
            var rows = new List<View> { Heading($"Day {day.Number} · {day.Name}", 17) };
            if (day.IsRestDay) rows.Add(MemberContentPage.Text("Rest day"));
            foreach (var exercise in day.Exercises)
                rows.Add(MemberContentPage.Text($"{exercise.Name} · {exercise.Sets} sets · " +
                    (exercise.DurationSeconds is int seconds ? $"{seconds} s" : $"{exercise.Reps} reps")));
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (plan.AssignmentId != Guid.Empty && plan.PlanId != Guid.Empty && day.Id != Guid.Empty &&
                !day.IsRestDay && day.Exercises.Length > 0 &&
                day.Exercises.All(item => item.Id != Guid.Empty && item.Mode is not null) &&
                today >= plan.StartDate && (plan.EndDate is null || today <= plan.EndDate.Value))
                rows.Add(AppControls.Action("Start or resume offline workout",
                    () => Navigation.PushAsync(new OfflinePlanWorkoutPage(api, plan, day))));
            content.Add(Card(rows.ToArray()));
        }
    }

    private async Task ShowDetailsAsync(Guid assignmentId)
    {
        var settings = await api.ReadSettingsAsync();
        MemberWorkoutPlanDetailResponse plan;
        try
        {
            MemberTrainingApi.RequireWorkoutConnectivity();
            plan = await api.GetAsync(assignmentId);
        }
        catch (Exception error) when (error is HttpRequestException { StatusCode: null } or TaskCanceledException)
        {
            var snapshot = await api.ReadPlanSnapshotAsync<OfflineTrainingPlan>(assignmentId.ToString("D"));
            if (snapshot is null) throw;
            ShowOfflinePlan(snapshot);
            return;
        }
        await api.StorePlanSnapshotAsync(assignmentId.ToString("D"), OfflineTrainingPlan.From(plan));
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
            content.Add(MemberNavigationTile.Create(ImageSource.FromFile("plan_schedule.png"), "Training schedule",
                () => Navigation.PushAsync(new WorkoutSchedulePage(api, assignmentId, assignment.StartDate))));

        content.Add(Heading("Training days", 22));
        if (plan.Days.Count == 0)
            content.Add(new Label { Text = "This plan has no scheduled days." });

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (assignment.StartDate > today)
            content.Add(new Label { Text = $"Logging opens on {assignment.StartDate:d MMM yyyy}." });
        else if (assignment.EndDate is { } end && end < today)
            content.Add(new Label { Text = $"This plan ended on {end:d MMM yyyy}." });
        var canStart = assignment.StartDate <= today && (assignment.EndDate is null || assignment.EndDate >= today);

        var activePath = $"{MemberTrainingApi.SessionsPath}/active";
        WorkoutSessionDetailResponse? active = await api.GetOptionalAsync<WorkoutSessionDetailResponse>(activePath);
        WorkoutSessionDetailResponse? completed = null;
        var dayRows = new List<Action>();
        var dayBusy = false;

        foreach (var day in plan.Days.OrderBy(day => day.DayNumber))
        {
            var dayCard = new VerticalStackLayout { Spacing = 8 };
            var feedback = new Label { FontSize = 13, TextColor = KineticLogPage.Muted };
            content.Add(Card(dayCard, feedback));
            dayRows.Add(RenderDay);
            RenderDay();

            void RenderDay()
            {
                dayCard.Children.Clear();
                var current = active is { } session && session.Session.MemberWorkoutPlanAssignmentId == assignmentId &&
                    session.Session.WorkoutPlanDayId == day.Id ? session : null;
                var saved = completed?.Session.WorkoutPlanDayId == day.Id ? completed : null;
                var header = new VerticalStackLayout { Spacing = 3 };
                header.Add(new Label { Text = $"Day {day.DayNumber}", FontSize = 13 });
                header.Add(Heading(day.Name, 19));
                header.Add(new Label
                {
                    Text = saved is not null ? "Workout saved" : current?.Session.Status switch
                    {
                        "InProgress" => "Workout in progress",
                        "Paused" => "Workout paused",
                        _ => day.IsRestDay ? "Rest day" : $"{day.Exercises.Count} exercises"
                    },
                    FontSize = 13
                });

                if (current is not null)
                {
                    var paused = current.Session.Status == "Paused";
                    var pause = AppControls.Action(paused ? "Resume" : "Pause",
                        () => RunDayAsync(() => ChangePauseAsync(current)), primary: false);
                    dayCard.Add(!paused && WorkoutDayLogging.CanFinish(current)
                        ? WorkoutIcon.Header(header, pause, AppControls.Action("Finish",
                            () => RunDayAsync(() => FinishAsync(current)), primary: true))
                        : WorkoutIcon.Header(header, pause));
                }
                else if (saved is null && canStart && !day.IsRestDay && day.Exercises.Count > 0)
                    dayCard.Add(WorkoutIcon.Header(header, AppControls.Action("Start workout", () => RunDayAsync(StartAsync))));
                else
                    dayCard.Add(header);
                if (!string.IsNullOrWhiteSpace(day.Description)) dayCard.Add(new Label { Text = day.Description });

                var position = 0;
                foreach (var planned in day.Exercises.OrderBy(exercise => exercise.ExerciseOrder))
                {
                    var exercise = (current ?? saved)?.Exercises.FirstOrDefault(item => item.WorkoutPlanExerciseId == planned.Id);
                    var measurement = planned.DurationSeconds is > 0
                        ? settings.FormatTimer(planned.DurationSeconds.Value) : $"{planned.Reps} reps";
                    var title = new VerticalStackLayout { Spacing = 3 };
                    title.Add(Heading(exercise?.ExerciseName ?? planned.ExerciseName, 16));
                    title.Add(new Label { Text = $"{WorkoutHistoryPage.FormatSetCount(planned.Sets)} · {measurement}", FontSize = 13 });
                    if (exercise is not null) title.Add(ExerciseCardView.DayStatus(exercise));

                    if (current?.Session.Status == "InProgress" && exercise is not null)
                        dayCard.Add(ExerciseCardView.Create(title, AppControls.Action(
                            exercise.Status is "Completed" or "Skipped" ? "View exercise" : "Log exercise",
                            () => RunDayAsync(async () =>
                            {
                                dayScroll = (Content as ScrollView)?.ScrollY;
                                await Navigation.PushAsync(new PlanWorkoutPage(api, assignmentId, day.Id,
                                    current, exercise.Id, UpdateActive));
                            }), primary: false), ++position, dayStatus: exercise.Status));
                    else
                        dayCard.Add(ExerciseCardView.Create(title,
                            ExerciseFormGuide.GuideButton(this, api, exercise?.ExerciseId ?? planned.ExerciseId,
                                exercise?.ExerciseName ?? planned.ExerciseName), ++position, dayStatus: exercise?.Status));
                }

                if (saved is not null)
                    dayCard.Add(AppControls.Action("View workout summary", () => Navigation.PushAsync(
                        new WorkoutHistoryDetailPage(api, saved.Session.Id)), primary: false));
            }

            async Task StartAsync()
            {
                active = await api.GetOptionalAsync<WorkoutSessionDetailResponse>(activePath);
                if (active is { } existing)
                {
                    if (existing.Session.MemberWorkoutPlanAssignmentId != assignmentId || existing.Session.WorkoutPlanDayId != day.Id)
                    {
                        feedback.Text = "Finish or discard your active workout before starting this day.";
                        RefreshDays();
                        return;
                    }
                    if (existing.Session.Status == "Paused")
                        active = await api.PostAsync<WorkoutSessionDetailResponse>(
                            $"{MemberTrainingApi.SessionsPath}/{existing.Session.Id}/resume",
                            new WorkoutSessionConcurrencyRequest { RowVersion = existing.Session.RowVersion });
                }
                else
                    active = await api.PostAsync<WorkoutSessionDetailResponse>($"{MemberTrainingApi.SessionsPath}/start",
                        new StartWorkoutSessionRequest
                        {
                            MemberWorkoutPlanAssignmentId = assignmentId, WorkoutPlanDayId = day.Id,
                            TimeZoneId = TimeZoneInfo.Local.Id, AllowIndependentExercises = true
                        });
                RefreshDays();
            }

            async Task ChangePauseAsync(WorkoutSessionDetailResponse current)
            {
                var action = current.Session.Status == "Paused" ? "resume" : "pause";
                var updated = await api.PostAsync<WorkoutSessionDetailResponse>(
                    $"{MemberTrainingApi.SessionsPath}/{current.Session.Id}/{action}",
                    new WorkoutSessionConcurrencyRequest { RowVersion = current.Session.RowVersion });
                UpdateActive(updated);
            }

            async Task FinishAsync(WorkoutSessionDetailResponse current)
            {
                var count = WorkoutDayLogging.UnfinishedCount(current);
                if (count > 0 && !await DisplayAlertAsync("Finish workout?",
                    WorkoutDayLogging.FinishMessage(count), "Finish workout", "Keep logging")) return;

                var result = await api.CompleteWorkoutAsync(current.Session.Id, current.Session.RowVersion, count > 0);
                if (result is null)
                {
                    feedback.Text = "Workout completion is queued. RepPath will retry when the connection returns.";
                    return;
                }
                UpdateActive(result);
                await api.HealthWorkoutSync.ExportAfterCompletionAsync(result.Session);
            }

            async Task RunDayAsync(Func<Task> action)
            {
                if (dayBusy) return;
                dayBusy = true;
                feedback.Text = "";
                try { await action(); }
                catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Conflict)
                {
                    feedback.Text = "The workout changed. Reopen the exercise or try again.";
                    try { active = await api.GetOptionalAsync<WorkoutSessionDetailResponse>(activePath); RefreshDays(); }
                    catch (Exception problem) when (problem is HttpRequestException or OperationCanceledException or JsonException) { }
                }
                catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
                { feedback.Text = "Could not update the workout. Check your connection and try again."; }
                finally { dayBusy = false; }
            }
        }

        void UpdateActive(WorkoutSessionDetailResponse session)
        {
            if (session.Session.Status == "Completed") completed = session;
            active = session.Session.Status is "InProgress" or "Paused" ? session : null;
            RefreshDays();
        }

        void RefreshDays()
        {
            foreach (var render in dayRows) render();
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
