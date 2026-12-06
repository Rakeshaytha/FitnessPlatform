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
    private readonly string? initialType;
    private readonly HorizontalStackLayout chipRow = new() { Spacing = 7 };
    private readonly List<(Button Button, string? Type, string? Muscle, string? Body)> chips = [];
    private bool applyingChip;
    private readonly SearchBar search = new() { Placeholder = "Search exercises" };
    private readonly Picker location = new() { Title = "Location" };
    private readonly Picker bodyPart = new() { Title = "Body part" };
    private readonly Picker muscle = new() { Title = "Muscle group" };
    private readonly Picker type = new() { Title = "Workout type" };
    private readonly Picker equipment = new() { Title = "Equipment" };
    private readonly Switch favourites = new();
    private readonly Entry supportingMuscle = new() { Placeholder = "For example, Core or Triceps", MaxLength = 100 };
    private readonly Switch wearableOnly = new();
    private readonly Picker grouping = new()
    {
        Title = "Group by",
        ItemsSource = new[] { "Muscle group", "Body part", "Workout type" },
        SelectedIndex = 0
    };
    private readonly Label status = Text("");
    private readonly VerticalStackLayout filters = new() { Spacing = 6, IsVisible = false };
    private readonly VerticalStackLayout groups = new() { Spacing = 9 };
    private readonly ScrollView categoryBar;
    private int revision;
    private bool ShowSubGroupGrid => Selection(type) is null && Selection(muscle) is null &&
        Selection(bodyPart) is null && Selection(location) is null && Selection(equipment) is null &&
        !favourites.IsToggled && !wearableOnly.IsToggled && string.IsNullOrWhiteSpace(search.Text) &&
        string.IsNullOrWhiteSpace(supportingMuscle.Text);
    private bool ready;

    public ExerciseLibraryPage(MemberTrainingApi api, Action<ExerciseResponse>? choose = null, string? initialMuscle = null, string? initialType = null, bool initialWearableOnly = false)
        : base(initialType ?? (string.IsNullOrEmpty(initialMuscle) ? choose is null ? "Exercise library" : "Choose an exercise" : initialMuscle))
    {
        this.api = api;
        this.choose = choose;
        this.initialMuscle = initialMuscle;
        if (choose is null && initialMuscle is null && initialType is null)
        {
            var downloads = new ToolbarItem { Text = "Downloaded exercise guides", Order = ToolbarItemOrder.Secondary };
            downloads.Clicked += async (_, _) => await Navigation.PushAsync(new OfflineExercisePackPage());
            ToolbarItems.Add(downloads);
        }
        this.initialType = initialType;
        wearableOnly.IsToggled = initialWearableOnly;
        wearableOnly.OnColor = KineticLogPage.Lime;
        SemanticProperties.SetDescription(wearableOnly, "Wearable sync only");
        Body.Children.RemoveAt(0);
        Body.Padding = new Thickness(14, 12, 14, 18);
        Body.Add(Card(WorkoutIcon.Header(search, WorkoutIcon.Create("☷", "Show or hide filters", () =>
        {
            filters.IsVisible = !filters.IsVisible;
            return Task.CompletedTask;
        })), WearableFilter()));
        categoryBar = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = chipRow, HorizontalScrollBarVisibility = ScrollBarVisibility.Never };
        Body.Add(categoryBar);
        filters.Add(Card(Field("Training location", location), Field("Body part", bodyPart), Field("Muscle group", muscle), Field("Supporting muscle", supportingMuscle),
            Field("Workout type", type), Field("Equipment", equipment), Field("Group by", grouping),
            WorkoutIcon.Header(Text("Favourites only"), favourites)));
        Body.Add(filters);
        if (choose is null)
        {
            var custom = new ToolbarItem { Text = "Add custom exercise", IconImageSource = WorkoutIcon.Image("+", primary: true) };
            custom.Clicked += async (_, _) => await Navigation.PushAsync(new CreateMemberExercisePage(api));
            ToolbarItems.Add(custom);
        }
        Body.Add(status);
        AddResults();

        search.TextChanged += async (_, _) => await SearchAsync(debounce: true);
        search.SearchButtonPressed += async (_, _) => await SearchAsync();
        foreach (var picker in new[] { location, bodyPart, muscle, type, equipment })
            picker.SelectedIndexChanged += async (_, _) =>
            {
                if (!ready || applyingChip) return;
                RefreshChips();
                await SearchAsync();
            };
        favourites.Toggled += async (_, _) => await SearchAsync();
        supportingMuscle.TextChanged += async (_, _) => await SearchAsync(debounce: true);
        wearableOnly.Toggled += async (_, _) => await SearchAsync();
        grouping.SelectedIndexChanged += async (_, _) =>
        {
            chips.Clear();
            chipRow.Clear();
            RefreshChips();
            await SearchAsync();
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!ready)
        {
            await RunAsync(async () =>
            {
                var options = await api.GetAsync<ExerciseFilterOptions>("api/exercise-library/filter-options");
                Populate(location, options.TrainingLocations, "All locations");
                Populate(bodyPart, ExerciseBodyRegion.Names, "All body parts");
                Populate(muscle, options.MuscleGroups, "All muscle groups");
                Populate(type, options.ExerciseTypes, "All workout types");
                if (initialType is not null && type.ItemsSource is { } types && types.Contains(initialType))
                    type.SelectedIndex = types.IndexOf(initialType);
                Populate(equipment, options.Equipment, "All equipment");
                if (initialMuscle is not null && muscle.ItemsSource is { } choices && choices.Contains(initialMuscle))
                    muscle.SelectedIndex = choices.IndexOf(initialMuscle);
                ready = true;
            }, "Could not load filters. You can still search by name.");
            ready = true;
        }
        RefreshChips();
        await SearchAsync();
    }

    private void RefreshChips()
    {
        if (chips.Count == 0)
        {
            AddChip("All", null, null);
            if (type.ItemsSource?.Contains("Cardio") == true)
                AddChip("Cardio", "Cardio", null);
            var picker = GroupPicker;
            foreach (var group in picker.ItemsSource?.Cast<string>().Skip(1) ?? Enumerable.Empty<string>())
            {
                if (picker == type && group == "Cardio") continue;
                AddChip(group, picker == type ? group : null, picker == muscle ? group : null,
                    picker == bodyPart ? group : null);
            }
        }

        var selectedType = Selection(type);
        var selectedMuscle = Selection(muscle);
        foreach (var chip in chips)
            SegmentedPills.SetSelected(chip.Button, selectedType == chip.Type && selectedMuscle == chip.Muscle && Selection(bodyPart) == chip.Body);

        void AddChip(string label, string? typeValue, string? muscleValue, string? bodyValue = null)
        {
            var chip = TextAction(label, () => SelectCategoryAsync(typeValue, muscleValue, bodyValue));
            chip.CornerRadius = 20;
            chip.MinimumHeightRequest = 44;
            chip.Padding = new Thickness(12, 4);
            chips.Add((chip, typeValue, muscleValue, bodyValue));
            chipRow.Add(chip);
        }
    }

    private View WearableFilter() => ExerciseSection.WearableFilter(wearableOnly);

    private static View Field(string label, View control) =>
        new VerticalStackLayout { Spacing = 2, Children = { Text(label), control } };

    private static void Populate(Picker picker, IEnumerable<string> options, string first)
    {
        picker.ItemsSource = new[] { first }.Concat(options).ToList();
        picker.SelectedIndex = 0;
    }

    private static string? Selection(Picker picker) => picker.SelectedIndex > 0 ? picker.SelectedItem as string : null;

    private Task SelectCategoryAsync(string? typeValue, string? muscleValue, string? bodyValue = null)
    {
        applyingChip = true;
        try
        {
            type.SelectedIndex = IndexOf(type, typeValue);
            muscle.SelectedIndex = IndexOf(muscle, muscleValue);
            bodyPart.SelectedIndex = IndexOf(bodyPart, bodyValue);
        }
        finally { applyingChip = false; }
        RefreshChips();
        return SearchAsync();
    }

    private static int IndexOf(Picker picker, string? value) =>
        value is null ? 0 : picker.ItemsSource?.IndexOf(value) ?? -1;

    private Task SearchAsync(bool debounce = false)
    {
        if (!ready) return Task.CompletedTask;
        Results.Children.Clear();
        groups.Children.Clear();
        if (ShowSubGroupGrid)
        {
            revision++;
            status.Text = "";
            RenderCategoryGrid();
            return Task.CompletedTask;
        }

        status.Text = "Searching…";
        return LoadAsync(1, new ExerciseDiscoveryQuery(search.Text, Selection(location), Selection(bodyPart),
            Selection(muscle), Selection(type), Selection(equipment), favourites.IsToggled,
            WearableOnly: wearableOnly.IsToggled, SupportingMuscle: supportingMuscle.Text), debounce);
    }

    private Picker GroupPicker => grouping.SelectedIndex switch
    {
        1 => bodyPart,
        2 => type,
        _ => muscle
    };

    private void RenderCategoryGrid()
    {
        var picker = GroupPicker;
        var names = picker.ItemsSource?.Cast<string>().Skip(1).ToArray() ?? [];
        if (names.Length == 0)
        {
            Results.Add(Text("Search by name to find an exercise."));
            return;
        }

        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10, ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) } };
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (index % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            async Task SelectAsync()
            {
                var load = SelectCategoryAsync(picker == type ? name : null, picker == muscle ? name : null, picker == bodyPart ? name : null);
                var selected = chips.FirstOrDefault(chip => chip.Type == Selection(type) && chip.Muscle == Selection(muscle) && chip.Body == Selection(bodyPart));
                if (selected.Button is not null)
                    await categoryBar.ScrollToAsync(selected.Button, ScrollToPosition.MakeVisible, animated: true);
                await load;
            }

            var icon = Text(name.ToUpperInvariant() switch
            {
                "CHEST" => "◒",
                "BACK" or "LATS" => "◈",
                "LEGS" or "QUADRICEPS" or "CALVES" or "HAMSTRINGS" or "LOWER BODY" => "Ⅱ",
                "BICEPS" or "TRICEPS" or "ARMS" => "⌁",
                "ABDOMINALS" or "CORE" => "▦",
                "SHOULDERS" => "◠",
                "CARDIO" => "♥",
                _ => picker == type ? "↗" : "◈"
            });
            AutomationProperties.SetIsInAccessibleTree(icon, false);
            icon.FontSize = 28;
            icon.TextColor = KineticLogPage.Lime;
            icon.HorizontalTextAlignment = TextAlignment.Center;
            var title = Text(name);
            title.HorizontalTextAlignment = TextAlignment.Center;
            title.FontAttributes = FontAttributes.Bold;
            var tile = Card(icon, title);
            tile.MinimumHeightRequest = 100;
            SemanticProperties.SetDescription(tile, $"Browse {name} exercises");
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await SelectAsync();
            tile.GestureRecognizers.Add(tap);
            grid.Add(tile, index % 2, index / 2);
        }
        Results.Add(grid);
    }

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

            Results.Children.Clear();
            Results.Add(groups);
            RenderExercises(results);
            if (page > 1)
                Results.Add(Action("Previous page", () => LoadAsync(page - 1, query)));
            if (results.Count == PageSize)
                Results.Add(Action("Next page", () => LoadAsync(page + 1, query)));
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Unauthorized && request == revision)
        {
            MainPage.ClearMemberSession();
            if (Window is { } window)
                window.Page = new MainPage();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (request == revision)
                status.Text = "Could not search exercises. Try again.";
        }
    }

    private void RenderExercises(List<ExerciseResponse> exercises)
    {
        groups.Children.Clear();
        if (exercises.Count == 0)
        {
            groups.Add(Text(wearableOnly.IsToggled ? "No exercises with wearable sync match these filters." : "No exercises matched. Try changing the filters."));
            return;
        }

        foreach (var exercise in exercises)
        {
            var name = Heading(exercise.Name, 16);
            var meta = Text(string.Join(" · ", new[] { exercise.Equipment, exercise.ExerciseType }
                    .Where(value => !string.IsNullOrWhiteSpace(value))));
            var info = new VerticalStackLayout { Spacing = 4, Children = { name, meta } };
            if (exercise.WearableActivity is not null)
                info.Add(ExerciseSection.WearableBadge());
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
            if (MemberPhotoPicker.PhotoSource(exercise.ImageUrl) is { } url)
            {
                var layout = new Grid
                {
                        ColumnSpacing = 9,
                        ColumnDefinitions = { new ColumnDefinition(new GridLength(88)), new ColumnDefinition(GridLength.Star) }
                };
                layout.Add(WorkoutThumbnail.Photo(url, 88, 82), 0);
                layout.Add(row, 1);
                groups.Add(Card(layout));
            }
            else
                groups.Add(Card(row));
        }
    }
}

internal sealed class LibraryExercisePage : KineticLogPage
{
    private readonly List<(LoggedSetFields Fields, Label Title, Border Card, View Actions, View Summary, ImageButton Edit)> sets = [];
    private readonly VerticalStackLayout fields = new() { Spacing = 6 };
    private readonly Label setsProgress = Text("0 sets recorded");
    private readonly Guid entryId = Guid.NewGuid();

    private readonly MemberAppSettings settings;
    private readonly WorkoutRestCountdown rest = new();
    private readonly ExerciseSetMode mode;
    private readonly bool showDistance;
    private readonly FitnessPlatform.Contracts.WorkoutSessions.ExerciseElapsedClock? exerciseClock;

    public LibraryExercisePage(MemberTrainingApi api, ExerciseResponse exercise, MemberAppSettings settings) : base("Exercise Log")
    {
        this.settings = settings;
        mode = ExerciseLoggingDefaults.ResolveMode(exercise.Name, exercise.ExerciseType, exercise.Equipment, exercise.TrackingMode);
        showDistance = mode.ShowsDistance(exercise.Equipment);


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
            favourite!.Source = WorkoutIcon.Image(exercise.IsFavourite ? "★" : "☆", primary: true);
            WorkoutIcon.Describe(favourite, exercise.IsFavourite ? "Remove from favourites" : "Add to favourites");
        }, "Could not update favourites. Try again."));
        var details = new VerticalStackLayout { Spacing = 10, IsVisible = false };
        details.Add(new ExerciseFormGuide(exercise, this));
        if (exercise.ReviewStatus == "Approved")
            details.Add(TextAction("Download offline guide", () => RunAsync(async () =>
            {
                try { await OfflineExercisePackPage.DownloadAsync(exercise, this); }
                catch (IOException) { await DisplayAlertAsync("Download unavailable", "Check your available storage and try again.", "OK"); }
            }, "Could not download this exercise guide.")));
        if (exercise.WearableActivity is not null)
            details.Add(Text("Wearable sync · Import this activity from Connected workouts."));
        details.Add(WorkoutIcon.Header(Text("Favourites"), favourite));
        details.Add(new ExerciseProgressSection(api, exercise.Id, settings, kinetic: true));

        var toggle = WorkoutIcon.Create("ⓘ", "Exercise form guide and details", () =>
        {
            details.IsVisible = !details.IsVisible;
            return Task.CompletedTask;
        });
        var title = new VerticalStackLayout { Spacing = 4, Children = { Heading(exercise.Name, 22), setsProgress } };
        Body.Add(Text(DateTime.Today.ToString("ddd, d MMM yyyy")));
        Body.Add(Card(WorkoutIcon.Header(title, toggle), details));
        if (exercise.WearableActivity is not null)
            Body.Add(Text("Wearable sync available"));

        if (settings.ShowsTimer(WorkoutTimerLevels.Exercise))
        {
            exerciseClock = new(DateTime.UtcNow);
            Body.Add(new WorkoutElapsedControl("Exercise timer", settings, exerciseClock: exerciseClock));
        }
        Body.Add(new PreviousExerciseSet(api, exercise.Id, settings));
        rest.ApplySettings(settings);
        Body.Add(rest);
        var setCard = Card(fields);
        setCard.StrokeThickness = 2;
        Body.Add(setCard);
        AddSet();
        Body.Add(WorkoutIcon.Header(Text("Save to workout history"), TextAction("Complete", () => RunAsync(async () =>
        {
            var values = new List<FitnessPlatform.Contracts.WorkoutSessions.LoggedExerciseSet>();
            foreach (var set in sets)
            {
                if (values.Count > 0 && set.Fields == sets[^1].Fields && !set.Fields.HasEnteredValues)
                    break;
                set.Fields.StopTiming();
                if (!set.Fields.TryRead(out var value))
                {
                    Results.Children.Clear();
                    Results.Add(Text(mode.ValidateSet(null, null, null) ?? "Check the set measurements."));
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
            await api.HealthWorkoutSync.ExportAfterCompletionAsync(result.Session);
            Body.Add(new WorkoutHighlight(api, result.Session.Id, () => Navigation.PushAsync(new WorkoutAnalyticsPage(api)), settings));
            Body.Add(Card(new ExerciseProgressSection(api, exercise.Id, settings, kinetic: true)));
            Body.Add(TextAction("Back to exercises", () => Navigation.PopAsync()));
            StyleLog(Body);
        }, "Could not save the exercise. Check your entries and try again."))));
        AddResults();
        SetLogLayout(rest);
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

        var set = new LoggedSetFields(settings: settings, mode: mode, showTimers: true, rest: rest, exerciseClock: exerciseClock, showDistance: showDistance);
        var title = Heading($"Set {sets.Count + 1}", 16);
        var summary = Text("");
        var recorded = new HorizontalStackLayout { Spacing = 8, IsVisible = false, Children = { CompletedMark(), summary } };
        var edit = WorkoutIcon.Create("✎", "Edit set", () =>
        {
            if (set.IsVisible)
            {
                if (!set.TryRead(out var updated))
                    return DisplayAlertAsync("Check this set", mode.ValidateSet(null, null, null) ?? "Enter valid measurements.", "OK");
                summary.Text = FormatSet(settings, updated);
            }
            set.IsVisible = !set.IsVisible;
            recorded.IsVisible = !set.IsVisible;
            return Task.CompletedTask;
        });
        edit.IsVisible = false;
        var remove = WorkoutIcon.Create("×", "Remove draft set", () =>
        {
            var index = sets.FindIndex(item => item.Fields == set);
            if (index < 0) return Task.CompletedTask;
            fields.Remove(sets[index].Card);
            sets.RemoveAt(index);
            if (sets.Count == 0) AddSet();
            else if (index == sets.Count)
            {
                sets[^1].Fields.SetTimingActive(true);
                sets[^1].Actions.IsVisible = true;
                sets[^1].Fields.IsVisible = true;
                sets[^1].Summary.IsVisible = false;
                sets[^1].Edit.IsVisible = false;
            }
            for (var i = index; i < sets.Count; i++)
                sets[i].Title.Text = $"Set {i + 1}";
            RefreshSetCount();
            return Task.CompletedTask;
        });
        var actions = set.SetActions(this, "Add New Set", () =>
        {
            if (sets.Count >= 50 || sets[^1].Fields != set || !set.TryRead(out var values))
                return Task.CompletedTask;
            set.StopTiming();
            set.SetTimingActive(false);
            set.IsVisible = false;
            summary.Text = FormatSet(settings, values);
            recorded.IsVisible = true;
            edit.IsVisible = true;
            rest.StartIfEnabled();
            AddSet();
            return Task.CompletedTask;
        }, showLabel: true);
        actions.IsVisible = sets.Count < 49;
        if (sets.Count > 0) sets[^1].Actions.IsVisible = false;
        var card = Card(WorkoutIcon.Header(title, edit, remove), recorded, set, actions);
        sets.Add((set, title, card, actions, recorded, edit));
        fields.Add(card);
        StyleLog(card);
        RefreshSetCount();
    }

    private void RefreshSetCount()
    {
        var count = Math.Max(0, sets.Count - 1);
        setsProgress.Text = $"{count} {(count == 1 ? "set" : "sets")} recorded";
    }
}
