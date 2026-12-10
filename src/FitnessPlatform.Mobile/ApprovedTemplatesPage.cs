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
    private readonly FlexLayout filterChips = FilterControls.ChipRow();
    private readonly string? initialType;
    private bool loaded;

    public ApprovedTemplatesPage(MemberTrainingApi api, string? focus = null, string? venue = null, string? workoutType = null) : base("Approved templates")
    {
        this.api = api;
        search.Text = focus;
        initialType = workoutType;
        if (!string.IsNullOrWhiteSpace(initialType))
        {
            type.ItemsSource = new[] { "All workout types", initialType };
            type.SelectedIndex = 1;
        }
        if (venue is not null)
        {
            var venues = location.ItemsSource!.Cast<string>().ToList();
            if (!venues.Contains(venue, StringComparer.OrdinalIgnoreCase)) venues.Add(venue);
            location.ItemsSource = venues;
            location.SelectedIndex = venues.FindIndex(value => string.Equals(value, venue, StringComparison.OrdinalIgnoreCase));
        }
        Body.Add(WorkoutIcon.Header(search, FilterControls.Trigger(EditFiltersAsync)));
        Body.Add(filterChips);
        search.SearchButtonPressed += async (_, _) => await ApplyAsync();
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
            var types = new[] { "All workout types" }.Concat(options.ExerciseTypes).ToList();
            if (initialType is not null && !types.Contains(initialType, StringComparer.OrdinalIgnoreCase)) types.Add(initialType);
            type.ItemsSource = types;
            type.SelectedIndex = Math.Max(0, types.FindIndex(value => string.Equals(value, initialType, StringComparison.OrdinalIgnoreCase)));
        }, "Could not load template filters.");
        await ApplyAsync();
    }

    private async Task EditFiltersAsync()
    {
        AppSelectionField[] fields = [location, days, bodyPart, type, equipment];
        var drafts = fields.Select(FilterControls.Draft).ToArray();
        var venues = location.ItemsSource!.Cast<string>().Select((value, index) => index == 0 ? "All" : value).ToArray();
        var locations = venues.Length <= 4 ? FilterControls.Segments(drafts[0], venues)
            : FilterControls.ChoicePills(drafts[0], venues, wrap: true);

        var dayLabels = new[] { "Any" }.Concat(Enumerable.Range(1, 7).Select(day => day.ToString())).ToArray();
        var regionLabels = new[] { "All" }.Concat(ExerciseBodyRegion.Names.Select(region =>
            region == "Lower body" ? "Legs" : region)).ToArray();
        var panel = new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                FilterControls.Field("Location", locations),
                FilterControls.Field("Days per week", FilterControls.ChoicePills(drafts[1], dayLabels, wrap: false)),
                FilterControls.Field("Target body parts", FilterControls.ChoicePills(drafts[2], regionLabels, wrap: true)),
                FilterControls.Field("Workout type", drafts[3]),
                FilterControls.Field("Equipment", drafts[4]),
                new Label { Text = "Equipment matching allows bodyweight and the selected equipment only.",
                    FontSize = 12, TextColor = KineticLogPage.Muted }
            }
        };
        var reset = AppControls.Action("Reset", () =>
        {
            foreach (var field in drafts) field.SelectedIndex = 0;
            return Task.CompletedTask;
        }, primary: false);

        if (!await FilterControls.ShowAsync(this, "Template filters", panel, reset)) return;
        for (var index = 0; index < fields.Length; index++)
            fields[index].SelectedIndex = drafts[index].SelectedIndex;
        await ApplyAsync();
    }

    private static string? Selected(AppSelectionField picker) => picker.SelectedIndex > 0 ? picker.SelectedItem as string : null;

    private Task ApplyAsync()
    {
        FilterControls.ShowChips(filterChips, Selected(location), days.SelectedIndex > 0 ? $"{days.SelectedIndex} days/week" : null,
            Selected(bodyPart), Selected(type), Selected(equipment));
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
        if (result.TotalPages is int last && page > Math.Max(1, last))
        {
            page = Math.Max(1, last);
            result = await api.GetAsync<AdminCatalogPage<MemberPlanOption>>(
                $"{MemberTrainingApi.PlansPath}/catalog?templatesOnly=true&page={page}{query}");
        }
        Results.Children.Clear();
        if (result.Items.Count == 0)
            Results.Add(Text("No approved templates matched your search."));
        foreach (var plan in result.Items)
            Results.Add(WorkoutPlanCard.Create(plan.Name, plan.CoverPhoto, plan.DaysPerWeek, plan.DurationWeeks,
                plan.TrainingLocation, plan.Tags, "Preview plan", () => Navigation.PushAsync(new TemplatePreviewPage(api, plan))));
        if (result.TotalPages is > 1)
            Results.Add(MemberPager.Create(page, result.TotalPages.Value, async target =>
            {
                await SearchAsync(target, query);
                await MemberPager.ScrollToAsync(this, Results);
            }, result.Items.Count, result.TotalRecords));
        loaded = true;
    }, "Could not load templates. Finish setting up your profile and try again.");

}

internal sealed class TemplatePreviewPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly MemberPlanOption plan;
    private readonly DatePicker startDate = new() { Date = DateTime.Today };
    private readonly FlexLayout filterChips = FilterControls.ChipRow();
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
