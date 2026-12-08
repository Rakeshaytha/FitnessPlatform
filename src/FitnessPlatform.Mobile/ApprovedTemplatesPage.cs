using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class ApprovedTemplatesPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly SearchBar search = new() { Placeholder = "Find a training plan" };
    private readonly AppSelectionField location = new() { Title = "Location", ItemsSource = new[] { "All locations", "Gym", "Home", "Mixed" }, SelectedIndex = 0 };
    private readonly AppSelectionField days = new() { Title = "Days per week", ItemsSource = new[] { "Any number" }.Concat(Enumerable.Range(1, 7).Select(day => day.ToString())).ToList(), SelectedIndex = 0 };
    private readonly AppSelectionField bodyPart = new() { Title = "Body part", ItemsSource = new[] { "All body parts" }.Concat(ExerciseBodyRegion.Names).ToList(), SelectedIndex = 0 };
    private readonly AppSelectionField equipment = new() { Title = "Available equipment" };
    private readonly AppSelectionField type = new() { Title = "Workout type" };
    private bool loaded;

    public ApprovedTemplatesPage(MemberTrainingApi api, string? focus = null, string? venue = null) : base("Approved templates")
    {
        this.api = api;
        search.Text = focus;
        if (venue is not null) location.SelectedItem = venue;
        Body.Add(search);
        search.SearchButtonPressed += async (_, _) => await ApplyAsync();
        Body.Add(AppControls.Action("Template filters", EditFiltersAsync, primary: false));
        Body.Add(Action("Find matching templates", ApplyAsync));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (loaded) return;
        await RunAsync(async () =>
        {
            var options = await api.GetAsync<ExerciseFilterOptions>("api/exercise-library/filter-options");
            equipment.ItemsSource = new[] { "Any equipment" }.Concat(options.Equipment).ToList();
            equipment.SelectedIndex = 0;
            type.ItemsSource = new[] { "All workout types" }.Concat(options.ExerciseTypes).ToList();
            type.SelectedIndex = 0;
        }, "Could not load template filters.");
        await ApplyAsync();
    }

    private async Task EditFiltersAsync()
    {
        AppSelectionField[] fields = [location, days, bodyPart, type, equipment];
        var original = fields.Select(field => field.SelectedIndex).ToArray();
        var panel = new VerticalStackLayout { Spacing = 8 };
        foreach (var field in fields) panel.Add(field);
        panel.Add(Text("Equipment matching allows bodyweight and the selected equipment only."));
        var apply = new Button();
        AppControls.StyleButton(apply, "Apply");
        var reset = AppControls.Action("Reset", () =>
        {
            foreach (var field in fields) field.SelectedIndex = 0;
            return Task.CompletedTask;
        }, primary: false);
        var applied = false;
        try { applied = await AppControls.ShowPanelAsync(this, "Template filters", panel, apply, reset); }
        finally
        {
            panel.Clear();
            if (!applied)
                for (var index = 0; index < fields.Length; index++) fields[index].SelectedIndex = original[index];
        }
        if (applied) await ApplyAsync();
    }

    private static string? Selected(AppSelectionField picker) => picker.SelectedIndex > 0 ? picker.SelectedItem as string : null;

    private Task ApplyAsync()
    {
        var query = new ExerciseDiscoveryQuery(search.Text, Selected(location), Selected(bodyPart),
            WorkoutType: Selected(type), Equipment: Selected(equipment)).ToQueryString();
        if (days.SelectedIndex > 0)
            query += $"&daysPerWeek={days.SelectedIndex}";
        return SearchAsync(1, query);
    }

    private Task SearchAsync(int page, string query) => RunAsync(async () =>
    {
        var result = await api.GetAsync<AdminCatalogPage<MemberPlanOption>>(
            $"{MemberTrainingApi.PlansPath}/catalog?templatesOnly=true&page={page}{query}");
        Results.Children.Clear();
        if (result.Items.Count == 0)
            Results.Add(Text("No approved templates matched your search."));
        foreach (var plan in result.Items)
        {
            Results.Add(Card(WorkoutThumbnail.NextTo(plan.CoverPhoto, Heading(plan.Name)), Text($"{plan.TrainingLocation} · {plan.DaysPerWeek} training days/week · {plan.DurationWeeks} weeks"),
                Text(plan.Description),
                Action("Preview plan", () => Navigation.PushAsync(new TemplatePreviewPage(api, plan)))));
        }
        if (page > 1)
            Results.Add(Action("Previous page", () => SearchAsync(page - 1, query)));
        if (result.HasNextPage)
            Results.Add(Action("Next page", () => SearchAsync(page + 1, query)));
        loaded = true;
    }, "Could not load templates. Finish setting up your profile and try again.");
}

internal sealed class TemplatePreviewPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly MemberPlanOption plan;
    private readonly DatePicker startDate = new() { Date = DateTime.Today };
    private bool loaded;

    public TemplatePreviewPage(MemberTrainingApi api, MemberPlanOption plan) : base(plan.Name)
    {
        this.api = api;
        this.plan = plan;
        if (MemberPhotoPicker.PhotoSource(plan.CoverPhoto) is { } photo)
            Body.Add(new Image { Source = photo, HeightRequest = 160, Aspect = Aspect.AspectFill });
        if (!string.IsNullOrWhiteSpace(plan.Description))
            Body.Add(Text(plan.Description));
        Body.Add(Action("Load training days", LoadAsync));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (!loaded)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        var settings = await api.ReadSettingsAsync();
        var days = await api.GetAsync<List<WorkoutPlanDayDetailResponse>>($"{MemberTrainingApi.PlansPath}/{plan.Id}/preview");
        Results.Children.Clear();
        foreach (var day in days.OrderBy(day => day.DayNumber))
        {
            var rows = new List<View> { Heading($"Day {day.DayNumber} · {day.Name}") };
            if (day.IsRestDay)
                rows.Add(Text("Rest day"));
            foreach (var exercise in day.Exercises.OrderBy(exercise => exercise.ExerciseOrder))
                rows.Add(Text(exercise.DurationSeconds is > 0
                    ? $"{exercise.ExerciseName} · {exercise.Sets} sets · {settings.FormatTimer(exercise.DurationSeconds.Value)}"
                    : $"{exercise.ExerciseName} · {exercise.Sets} sets · {exercise.Reps} reps"));
            Results.Add(Card(rows.ToArray()));
        }

        Results.Add(MemberNavigationTile.Create("＋", "Copy and customize", () =>
            Navigation.PushAsync(new CreateTrainingPlanPage(api, settings, plan, days))));
        if (plan.IsSaved)
            Results.Add(Text("This template is already in My workout plans."));
        else
        {
            var start = TextAction("Start Plan", SaveAsync);
            start.MinimumHeightRequest = 48;
            start.CornerRadius = 24;
            Results.Add(Card(Text("Start date"), FilledControl.Columns(FilledControl.Surface(startDate), start)));
            SemanticProperties.SetDescription(startDate, "Start date");
        }
        loaded = true;
    }, "Could not load the training days. Try again.");

    private Task SaveAsync() => RunAsync(async () =>
    {
        await api.PostAsync($"{MemberTrainingApi.PlansPath}/{plan.Id}/select",
            new SelectMemberPlanRequest(DateOnly.FromDateTime(startDate.Date ?? DateTime.Today)));
        await Navigation.PopToRootAsync();
    }, "Could not add the plan. Check your profile and try again.");
}
