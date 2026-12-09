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
    private readonly Dictionary<string, int> muscleCounts = new(StringComparer.OrdinalIgnoreCase);
    private bool applyingChip;
    private readonly SearchBar search = new() { Placeholder = "Search exercises" };
    private readonly AppSelectionField location = new() { Title = "Location" };
    private readonly AppSelectionField bodyPart = new() { Title = "Body part" };
    private readonly AppSelectionField muscle = new() { Title = "Muscle group" };
    private readonly AppSelectionField type = new() { Title = "Workout type" };
    private readonly AppSelectionField equipment = new() { Title = "Equipment" };
    private readonly Switch favourites = new();
    private readonly Entry supportingMuscle = new() { Placeholder = "For example, Core or Triceps", MaxLength = 100 };
    private readonly Switch wearableOnly = new();
    private readonly AppSelectionField grouping = new()
    {
        Title = "Group by",
        ItemsSource = new[] { "Muscle group", "Body part", "Workout type" },
        SelectedIndex = 0
    };
    private readonly Label status = Text("");
    private readonly VerticalStackLayout activeFilters = new() { Spacing = 6 };
    private bool editingFilters;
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
        var filterShortcut = new ToolbarItem { Text = "Filters", IconImageSource = WorkoutIcon.Image("☷", primary: true) };
        filterShortcut.Clicked += async (_, _) => await EditFiltersAsync();
        ToolbarItems.Add(filterShortcut);
        var filter = WorkoutIcon.Create("☷", "Exercise filters", EditFiltersAsync);
        filter.BackgroundColor = KineticLogPage.Raised;
        var searchPanel = Card(WorkoutIcon.Header(search, filter));
        searchPanel.Padding = new Thickness(8, 2);
        searchPanel.BackgroundColor = KineticLogPage.Raised;
        Body.Add(Card(searchPanel, WearableFilter()));
        Body.Add(activeFilters);
        categoryBar = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = chipRow, HorizontalScrollBarVisibility = ScrollBarVisibility.Never };
        Body.Add(categoryBar);
        Body.Add(status);
        AddResults();

        search.TextChanged += async (_, _) => await SearchAsync(debounce: true);
        search.SearchButtonPressed += async (_, _) => await SearchAsync();
        foreach (var picker in new[] { location, bodyPart, muscle, type, equipment })
            picker.SelectedIndexChanged += async (_, _) =>
            {
                if (!ready || applyingChip || editingFilters) return;
                RefreshChips();
                await SearchAsync();
            };
        favourites.Toggled += async (_, _) => await SearchAsync();
        supportingMuscle.TextChanged += async (_, _) => await SearchAsync(debounce: true);
        wearableOnly.Toggled += async (_, _) => await SearchAsync();
        grouping.SelectedIndexChanged += async (_, _) =>
        {
            if (editingFilters) return;
            chips.Clear();
            chipRow.Clear();
            RefreshChips();
            await SearchAsync();
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (editingFilters) return;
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
                try
                {
                    var categoryCounts = await api.GetAsync<List<ExerciseGroupTile>>("api/exercise-library/groups");
                    foreach (var group in categoryCounts)
                        if (group.ExerciseCount is int count) muscleCounts[group.Name] = count;
                }
                catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
                {
                    // Category browsing remains available if counts cannot be loaded.
                }
                ready = true;
            }, "Could not load filters. You can still search by name.");
            ready = true;
        }
        RefreshChips();
        await SearchAsync();
    }

    private AppSelectionField[] AdvancedFields => [location, bodyPart, muscle, type, equipment, grouping];

    private async Task EditFiltersAsync()
    {
        var fields = AdvancedFields;
        var indexes = fields.Select(field => field.SelectedIndex).ToArray();
        var supporting = supportingMuscle.Text;
        var onlyFavourites = favourites.IsToggled;
        var onlyWearable = wearableOnly.IsToggled;
        var wearable = new Switch { IsToggled = onlyWearable, OnColor = KineticLogPage.Lime };
        favourites.OnColor = KineticLogPage.Lime;
        var content = new VerticalStackLayout { Spacing = 8, Children =
        {
            location, bodyPart, muscle, Field("Supporting muscle", supportingMuscle), type, equipment, grouping,
            WorkoutIcon.Header(Text("Favourites only"), favourites),
            WorkoutIcon.Header(Text("Wearable sync only"), wearable)
        } };
        var apply = new Button();
        AppControls.StyleButton(apply, "Apply");
        var reset = AppControls.Action("Reset", () =>
        {
            foreach (var field in fields) field.SelectedIndex = 0;
            supportingMuscle.Text = "";
            favourites.IsToggled = wearable.IsToggled = false;
            return Task.CompletedTask;
        }, primary: false);
        editingFilters = true;
        var applied = false;
        try
        {
            applied = await AppControls.ShowPanelAsync(this, "Exercise filters", content, apply, reset);
            if (applied) wearableOnly.IsToggled = wearable.IsToggled;
        }
        finally
        {
            content.Clear();
            // Supporting muscle and favourites are nested in disposable rows.
            if (supportingMuscle.Parent is Layout field) field.Remove(supportingMuscle);
            if (favourites.Parent is Layout row) row.Remove(favourites);
            if (!applied)
            {
                for (var index = 0; index < fields.Length; index++) fields[index].SelectedIndex = indexes[index];
                supportingMuscle.Text = supporting;
                favourites.IsToggled = onlyFavourites;
            }
            editingFilters = false;
        }
        if (!applied) return;
        chips.Clear();
        chipRow.Clear();
        RefreshChips();
        await SearchAsync();
    }

    private void RefreshActiveFilters()
    {
        activeFilters.Clear();
        var row = new HorizontalStackLayout { Spacing = 7 };
        foreach (var field in AdvancedFields)
        {
            if (Selection(field) is not { } value) continue;
            row.Add(AppControls.Chip(value, () =>
            {
                field.SelectedIndex = 0;
                return Task.CompletedTask;
            }));
        }
        if (!string.IsNullOrWhiteSpace(supportingMuscle.Text))
            row.Add(AppControls.Chip(supportingMuscle.Text, () =>
            {
                supportingMuscle.Text = "";
                return Task.CompletedTask;
            }));
        if (favourites.IsToggled)
            row.Add(AppControls.Chip("Favourites", () =>
            {
                favourites.IsToggled = false;
                return Task.CompletedTask;
            }));
        if (wearableOnly.IsToggled)
            row.Add(AppControls.Chip("Wearable sync", () =>
            {
                wearableOnly.IsToggled = false;
                return Task.CompletedTask;
            }));
        if (row.Children.Count > 0)
            activeFilters.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = row,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Never });
    }

    private void RefreshChips()
    {
        if (chips.Count == 0)
        {
            if (choose is null)
            {
                var add = AppControls.Action("+ Add", () => Navigation.PushAsync(new CreateMemberExercisePage(api)), primary: false);
                add.TextColor = KineticLogPage.Lime;
                add.FontSize = 13;
                add.CornerRadius = 20;
                add.MinimumHeightRequest = 44;
                SemanticProperties.SetDescription(add, "Add custom exercise");
                chipRow.Add(add);
            }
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
            var chip = TextAction(CategoryLabel(label), () => SelectCategoryAsync(typeValue, muscleValue, bodyValue));
            chip.CornerRadius = 20;
            chip.MinimumHeightRequest = 44;
            chip.Padding = new Thickness(12, 4);
            chips.Add((chip, typeValue, muscleValue, bodyValue));
            chipRow.Add(chip);
        }
    }

    private static string CategoryLabel(string name) =>
        string.Equals(name, "Cardiovascular & Full Body", StringComparison.OrdinalIgnoreCase)
            ? "Cardio & Full Body" : name;

    private View WearableFilter() => ExerciseSection.WearableFilter(wearableOnly);

    private static View Field(string label, View control) =>
        new VerticalStackLayout { Spacing = 2, Children = { Text(label), control } };

    private static void Populate(AppSelectionField picker, IEnumerable<string> options, string first)
    {
        picker.ItemsSource = new[] { first }.Concat(options).ToList();
        picker.SelectedIndex = 0;
    }

    private static string? Selection(AppSelectionField picker) => picker.SelectedIndex > 0 ? picker.SelectedItem as string : null;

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

    private static int IndexOf(AppSelectionField picker, string? value) =>
        value is null ? 0 : picker.ItemsSource?.IndexOf(value) ?? -1;

    private Task SearchAsync(bool debounce = false)
    {
        if (!ready || editingFilters) return Task.CompletedTask;
        RefreshActiveFilters();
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

    private AppSelectionField GroupPicker => grouping.SelectedIndex switch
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
                "CARDIO" or "CARDIOVASCULAR & FULL BODY" => "♡",
                "CORE & BACK" => "▥",
                _ => picker == type ? "↗" : "◈"
            });
            AutomationProperties.SetIsInAccessibleTree(icon, false);
            icon.FontSize = 28;
            icon.TextColor = KineticLogPage.Lime;
            icon.HorizontalTextAlignment = TextAlignment.Center;
            var caption = CategoryLabel(name);
            var title = Text(caption);
            title.HorizontalTextAlignment = TextAlignment.Center;
            title.FontAttributes = FontAttributes.Bold;
            title.TextColor = KineticLogPage.Ink;
            var tile = Card(icon, title);
            tile.BackgroundColor = KineticLogPage.Surface;
            tile.MinimumHeightRequest = 102;
            tile.Padding = new Thickness(10, 12);
            var description = $"Browse {caption} exercises";
            if (picker == muscle && muscleCounts.TryGetValue(name, out var count) && tile.Content is Layout layout)
            {
                var countText = $"{count} {(count == 1 ? "exercise" : "exercises")}";
                layout.Children.Add(new Label { Text = countText, FontSize = 12, TextColor = KineticLogPage.Muted,
                    HorizontalTextAlignment = TextAlignment.Center });
                description += $", {countText}";
            }
            SemanticProperties.SetDescription(tile, description);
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
            Body.Add(new WorkoutElapsedControl("Exercise time", settings, exerciseClock: exerciseClock));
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
        Task RemoveDraft()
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
        }
        var remove = WorkoutIcon.Create("×", "Remove draft set", RemoveDraft);
        var actions = set.SetActions(this, "Log set", () =>
        {
            if (sets.Count >= 50 || sets[^1].Fields != set || !set.TryRead(out var values))
                return Task.CompletedTask;
            set.StopTiming();
            set.SetTimingActive(false);
            set.IsVisible = false;
            summary.Text = FormatSet(settings, values);
            recorded.IsVisible = true;
            edit.IsVisible = true;
            WorkoutRestCountdown.ConfirmSet();
            AddSet();
            var next = sets[^1];
            rest.StartIfEnabled(summary: $"Set logged · {FormatSet(settings, values)}", undo: async () =>
            {
                if (sets.Count < 2 || sets[^1].Fields != next.Fields || sets[^2].Fields != set) return;
                if (next.Fields.HasEnteredValues && !await DisplayAlertAsync("Undo last set?",
                    "The measurements in the next set draft will be cleared.", "Undo", "Keep"))
                    return;
                fields.Remove(next.Card);
                sets.RemoveAt(sets.Count - 1);
                set.IsVisible = true;
                recorded.IsVisible = edit.IsVisible = false;
                sets[^1].Actions.IsVisible = true;
                rest.Stop();
                set.SetTimingActive(true);
                RefreshSetCount();
            });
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
