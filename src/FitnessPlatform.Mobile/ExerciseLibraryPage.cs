using System.Net;
using System.Text.Json;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseLibraryPage : MemberContentPage
{
    private const int PageSize = 15;
    private readonly MemberTrainingApi api;
    private readonly Action<ExerciseResponse>? choose;
    private readonly string? initialMuscle;
    private readonly bool browseGroups;
    private readonly SearchBar search = new() { Placeholder = "Search exercises" };
    private readonly Picker location = new() { Title = "Location" };
    private readonly Picker bodyPart = new() { Title = "Body part" };
    private readonly Picker muscle = new() { Title = "Muscle group" };
    private readonly Picker type = new() { Title = "Workout type" };
    private readonly Picker equipment = new() { Title = "Equipment" };
    private readonly Switch favourites = new();
    private readonly Picker grouping = new()
    {
        Title = "Group by",
        ItemsSource = new[] { "Muscle group", "Body part", "Workout type" },
        SelectedIndex = 0
    };
    private readonly Label status = Text("");
    private readonly VerticalStackLayout filters = new() { Spacing = 6, IsVisible = false };
    private readonly VerticalStackLayout groups = new() { Spacing = 9 };
    private List<ExerciseResponse> pageItems = [];
    private int revision;
    private bool ready;

    public ExerciseLibraryPage(MemberTrainingApi api, Action<ExerciseResponse>? choose = null, string? initialMuscle = null)
        : base(string.IsNullOrEmpty(initialMuscle) ? choose is null ? "Exercise library" : "Choose an exercise" : initialMuscle)
    {
        this.api = api;
        this.choose = choose;
        this.initialMuscle = initialMuscle;
        browseGroups = choose is null && initialMuscle is null;
        if (browseGroups)
        {
            Body.Add(WorkoutIcon.Header(Heading("Muscle groups"),
                WorkoutIcon.Create("+", "Add custom exercise", () => Navigation.PushAsync(new CreateMemberExercisePage(api)))));
            AddResults();
            return;
        }
        Body.Add(Card(WorkoutIcon.Header(Heading("Find an exercise"), WorkoutIcon.Create("☷", "Show or hide filters", () =>
        {
            filters.IsVisible = !filters.IsVisible;
            return Task.CompletedTask;
        })), search));
        filters.Add(Card(Field("Training location", location), Field("Body part", bodyPart), Field("Muscle group", muscle),
            Field("Workout type", type), Field("Equipment", equipment), Field("Group by", grouping),
            WorkoutIcon.Header(Text("Favourites only"), favourites)));
        Body.Add(filters);
        Body.Add(WorkoutIcon.Header(Heading("Custom exercise"),
            WorkoutIcon.Create("+", "Add custom exercise", () => Navigation.PushAsync(new CreateMemberExercisePage(api)))));
        Body.Add(status);
        AddResults();

        search.TextChanged += async (_, _) => await SearchAsync(debounce: true);
        search.SearchButtonPressed += async (_, _) => await SearchAsync();
        foreach (var picker in new[] { location, bodyPart, muscle, type, equipment })
            picker.SelectedIndexChanged += async (_, _) => await SearchAsync();
        favourites.Toggled += async (_, _) => await SearchAsync();
        grouping.SelectedIndexChanged += (_, _) => RenderGroups();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (browseGroups)
        {
            await LoadGroupTilesAsync();
            return;
        }
        if (!ready)
        {
            await RunAsync(async () =>
            {
                var options = await api.GetAsync<ExerciseFilterOptions>("api/exercise-library/filter-options");
                Populate(location, options.TrainingLocations, "All locations");
                Populate(bodyPart, ExerciseBodyRegion.Names, "All body parts");
                Populate(muscle, options.MuscleGroups, "All muscle groups");
                Populate(type, options.ExerciseTypes, "All workout types");
                Populate(equipment, options.Equipment, "All equipment");
                if (initialMuscle is not null && muscle.ItemsSource is { } choices && choices.Contains(initialMuscle))
                    muscle.SelectedIndex = choices.IndexOf(initialMuscle);
                ready = true;
            }, "Could not load filters. You can still search by name.");
            ready = true;
        }
        await SearchAsync();
    }

    private Task LoadGroupTilesAsync() => RunAsync(async () =>
    {
        var availableGroups = await api.GetAsync<List<ExerciseGroupTile>>("api/exercise-library/groups");
        var tiles = availableGroups.Select(group => BrowseTile.Create(group.Name, group.ImageUrl, "◫",
            () => Navigation.PushAsync(new ExerciseLibraryPage(api, initialMuscle: group.Name)))).ToList();
        tiles.Add(BrowseTile.Create("All exercises", null, "⌕",
            () => Navigation.PushAsync(new ExerciseLibraryPage(api, initialMuscle: ""))));
        Results.Children.Clear();
        Results.Add(BrowseTile.Grid(tiles));
    }, "Could not load muscle groups. Reopen the Exercise Library to retry.");

    private static View Field(string label, View control) =>
        new VerticalStackLayout { Spacing = 2, Children = { Text(label), control } };

    private static void Populate(Picker picker, IEnumerable<string> options, string first)
    {
        picker.ItemsSource = new[] { first }.Concat(options).ToList();
        picker.SelectedIndex = 0;
    }

    private static string? Selection(Picker picker) => picker.SelectedIndex > 0 ? picker.SelectedItem as string : null;

    private Task SearchAsync(bool debounce = false) => !ready ? Task.CompletedTask : LoadAsync(1,
        new ExerciseDiscoveryQuery(search.Text, Selection(location), Selection(bodyPart), string.IsNullOrEmpty(initialMuscle) ? Selection(muscle) : initialMuscle,
            Selection(type), Selection(equipment), favourites.IsToggled), debounce);

    private async Task LoadAsync(int page, ExerciseDiscoveryQuery query, bool debounce = false)
    {
        var request = ++revision;
        if (debounce)
            await Task.Delay(280);
        if (request != revision) return;
        status.Text = "Searching…";
        try
        {
            var results = await api.GetAsync<List<ExerciseResponse>>(
                $"api/exercise-library/?page={page}&pageSize={PageSize}{query.ToQueryString()}");
            if (request != revision) return;
            status.Text = "";
            pageItems = results;
            Results.Children.Clear();
            Results.Add(groups);
            RenderGroups();
            if (page > 1)
                Results.Add(Action("Previous page", () => LoadAsync(page - 1, query)));
            if (results.Count == PageSize)
                Results.Add(Action("Next page", () => LoadAsync(page + 1, query)));
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Unauthorized && request == revision)
        {
            SecureStorage.Default.Remove(MainPage.MemberTokenKey);
            if (Window is { } window)
                window.Page = new MainPage();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (request == revision)
                status.Text = "Could not search exercises. Try again.";
        }
    }

    private void RenderGroups()
    {
        groups.Children.Clear();
        if (pageItems.Count == 0)
        {
            groups.Add(Text("No exercises matched. Try changing the filters."));
            return;
        }

        foreach (var group in pageItems.GroupBy(GroupName, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key))
        {
            groups.Add(ExerciseSection.Band(group.Key, "›", progress: false));
            foreach (var exercise in group)
            {
                var name = Heading(exercise.Name, 16);
                var meta = Text(string.Join(" · ", new[] { exercise.Equipment, exercise.ExerciseType }
                    .Where(value => !string.IsNullOrWhiteSpace(value))));
                var info = new VerticalStackLayout { Spacing = 4, Children = { name, meta } };
                var action = WorkoutIcon.Create(choose is null ? "›" : "+",
                    choose is null ? $"View {exercise.Name}" : $"Add {exercise.Name}", async () =>
                    {
                        if (choose is null)
                            await Navigation.PushAsync(new LibraryExercisePage(api, exercise, await api.ReadSettingsAsync()));
                        else
                        {
                            choose(exercise);
                            await Navigation.PopAsync();
                        }
                    });
                var row = WorkoutIcon.Header(info, action);
                if (Uri.TryCreate(exercise.ImageUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
                {
                    var layout = new Grid
                    {
                        ColumnSpacing = 9,
                        ColumnDefinitions = { new ColumnDefinition(new GridLength(88)), new ColumnDefinition(GridLength.Star) }
                    };
                    layout.Add(new Image { Source = ImageSource.FromUri(url), HeightRequest = 82, Aspect = Aspect.AspectFill }, 0);
                    layout.Add(row, 1);
                    groups.Add(Card(layout));
                }
                else
                    groups.Add(Card(row));
            }
        }
    }

    private string GroupName(ExerciseResponse exercise)
    {
        var name = grouping.SelectedIndex switch
        {
            1 => ExerciseBodyRegion.FromMuscleGroup(exercise.MuscleGroup),
            2 => exercise.ExerciseType,
            _ => exercise.MuscleGroup
        };
        return string.IsNullOrWhiteSpace(name) ? "Other or unspecified" : name.Trim();
    }
}

internal sealed class LibraryExercisePage : MemberContentPage
{
    private readonly List<(LoggedSetFields Fields, Label Title, Border Card)> sets = [];
    private readonly VerticalStackLayout fields = new() { Spacing = 8 };
    private readonly Guid entryId = Guid.NewGuid();

    private readonly MemberAppSettings settings;
    private readonly WorkoutRestCountdown rest = new();
    private readonly bool durationFirst;
    private readonly FitnessPlatform.Contracts.WorkoutSessions.ExerciseElapsedClock? exerciseClock;

    public LibraryExercisePage(MemberTrainingApi api, ExerciseResponse exercise, MemberAppSettings settings) : base(exercise.Name)
    {
        this.settings = settings;
        durationFirst = FitnessPlatform.Contracts.Exercises.ExerciseLoggingDefaults.PrefersDuration(exercise.Name, exercise.ExerciseType);
        if (Uri.TryCreate(exercise.ImageUrl, UriKind.Absolute, out var image) && image.Scheme == Uri.UriSchemeHttps)
            Body.Add(new Image { Source = ImageSource.FromUri(image), HeightRequest = 158, Aspect = Aspect.AspectFit });
        if (!string.IsNullOrWhiteSpace(exercise.Instructions))
            Body.Add(Text(exercise.Instructions));

        ImageButton? favourite = null;
        favourite = WorkoutIcon.Create(exercise.IsFavourite ? "★" : "☆",
            exercise.IsFavourite ? "Remove from favourites" : "Add to favourites", () => RunAsync(async () =>
        {
            var route = $"api/exercise-library/{exercise.Id}/favourite";
            if (exercise.IsFavourite)
                await api.DeleteAsync(route);
            else
                await api.PutAsync(route, new { });
            exercise.IsFavourite = !exercise.IsFavourite;
            favourite!.Source = WorkoutIcon.Image(exercise.IsFavourite ? "★" : "☆");
            WorkoutIcon.Describe(favourite, exercise.IsFavourite ? "Remove from favourites" : "Add to favourites");
        }, "Could not update favourites. Try again."));
        Body.Add(Card(WorkoutIcon.Header(ExerciseSection.Band("Favourites", "☆", progress: false), favourite)));
        Body.Add(Card(new ExerciseProgressSection(api, exercise.Id, settings)));
        Body.Add(ExerciseSection.Band("Log exercise", "＋", progress: false));
        if (settings.ShowsTimer(WorkoutTimerLevels.Exercise))
        {
            exerciseClock = new(DateTime.UtcNow);
            Body.Add(new WorkoutElapsedControl("Exercise timer", settings, exerciseClock: exerciseClock));
        }
        Body.Add(TextAction("Add next set", () =>
            {
                if (sets.Count < 50)
                {
                    var previous = sets.LastOrDefault().Fields;
                    previous?.StopTiming();
                    var previousCompleted = previous is not null && previous.TryRead(out _);
                    if (previousCompleted) rest.StartIfEnabled();
                    previous?.SetTimingActive(false);
                    AddSet();
                }
                return Task.CompletedTask;
            }));
        Body.Add(new PreviousExerciseSet(api, exercise.Id, settings));
        rest.ApplySettings(settings);
        Body.Add(rest);
        Body.Add(fields);
        AddSet();
        Body.Add(TextAction("Save to workout history", () => RunAsync(async () =>
        {
            var values = new List<FitnessPlatform.Contracts.WorkoutSessions.LoggedExerciseSet>();
            foreach (var set in sets)
            {
                set.Fields.StopTiming();
                if (!set.Fields.TryRead(out var value))
                {
                    Results.Children.Clear();
                    Results.Add(Text("Enter positive reps or duration for each set. Weight is optional."));
                    return;
                }
                values.Add(value);
            }
            var result = await api.PostAsync<FitnessPlatform.Contracts.WorkoutSessions.WorkoutSessionDetailResponse>($"{MemberTrainingApi.SessionsPath}/log-exercise",
                new FitnessPlatform.Contracts.WorkoutSessions.LogExerciseRequest(entryId, exercise.Id, TimeZoneInfo.Local.Id, values));
            rest.Stop();
            Body.Children.Clear();
            Body.Add(Heading(exercise.Name, 26));
            Body.Add(Text("Exercise saved to workout history."));
            Body.Add(new WorkoutHighlight(api, result.Session.Id, () => Navigation.PushAsync(new WorkoutAnalyticsPage(api)), settings));
            Body.Add(Card(new ExerciseProgressSection(api, exercise.Id, settings)));
            Body.Add(Action("Back to exercises", () => Navigation.PopAsync()));
        }, "Could not save the exercise. Check your entries and try again.")));
        AddResults();
    }

    protected override void OnDisappearing()
    {
        rest.Stop();
        base.OnDisappearing();
    }

    private void AddSet()
    {
        if (sets.Count >= 50)
            return;

        var set = new LoggedSetFields(settings: settings, durationFirst: durationFirst, showTimers: true, isResting: () => rest.IsResting, exerciseClock: exerciseClock);
        var title = Heading($"Set {sets.Count + 1}");
        var remove = WorkoutIcon.Create("×", "Remove draft set", () =>
        {
            var index = sets.FindIndex(item => item.Fields == set);
            if (index < 0) return Task.CompletedTask;
            fields.Remove(sets[index].Card);
            sets.RemoveAt(index);
            if (sets.Count == 0) AddSet();
            else if (index == sets.Count) sets[^1].Fields.SetTimingActive(true);
            for (var i = index; i < sets.Count; i++)
                sets[i].Title.Text = $"Set {i + 1}";
            return Task.CompletedTask;
        });
        var card = Card(WorkoutIcon.Header(title, remove), set);
        sets.Add((set, title, card));
        fields.Add(card);
    }
}
