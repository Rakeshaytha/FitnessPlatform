using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class CreateMemberExercisePage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry name = new() { Placeholder = "Enter exercise name", MaxLength = 100, FontSize = 17 };
    private readonly IReadOnlyList<string> categories;
    private readonly Action<string> onSaved;
    private readonly Button muscle;
    private string? selectedMuscle;
    private static readonly string[] Locations = ["Home", "Gym", "Mixed"];
    private static readonly string[] ExerciseTypes = ["Strength", "Cardio", "Mobility"];
    private readonly AppSelectionField equipment = new() { Title = "Choose equipment", IsVisible = false };
    private bool equipmentRequired;
    private string location = "Mixed";
    private string exerciseType = "Strength";
    private readonly Editor instructions = new() { Placeholder = "Describe how to perform the exercise", MaxLength = 1000, AutoSize = EditorAutoSizeOption.TextChanges };
    private readonly MemberPhotoPicker image = new("Exercise photo");

    public CreateMemberExercisePage(MemberTrainingApi api, IReadOnlyList<string> categories, IReadOnlyList<string> equipmentOptions, Action<string> onSaved) : base("Add custom exercise")
    {
        this.api = api;
        this.categories = categories;
        this.onSaved = onSaved;
        muscle = AppControls.Action("Choose muscle group  ▾", ChooseMuscleAsync, primary: false);
        equipment.ItemsSource = equipmentOptions
            .Where(item => item.Length <= 50 && item is not ("Bodyweight" or "None" or "No equipment"))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        SegmentedPills requiredChoice = null!;
        requiredChoice = new SegmentedPills(["Yes", "No"], option =>
        {
            equipmentRequired = option == 0;
            requiredChoice.Select(option);
            equipment.IsVisible = equipmentRequired;
            if (!equipmentRequired) equipment.SelectedIndex = -1;
            return Task.CompletedTask;
        });
        requiredChoice.Select(1);

        SegmentedPills locationChoice = null!;
        locationChoice = new SegmentedPills(Locations, option =>
        {
            location = Locations[option];
            locationChoice.Select(option);
            return Task.CompletedTask;
        });
        locationChoice.Select(Array.IndexOf(Locations, location));
        SemanticProperties.SetDescription(name, "Exercise name");
        SemanticProperties.SetDescription(instructions, "Instructions, optional");
        Body.Add(Text("This exercise is private to your account. You can log it or add it to your plans."));
        Body.Add(Card(Heading("Exercise name", 17), name, Text("Instructions (optional)"), instructions,
            Text("Muscle group"), muscle, Text("Equipment required?"), requiredChoice, equipment,
            Text("Training location"), locationChoice, Text("Exercise type"), ExerciseTypeCards(), image));
        Body.Add(Action("Save exercise", SaveAsync));
        AddResults();
    }

    private Grid ExerciseTypeCards()
    {
        var grid = new Grid { ColumnSpacing = 6 };
        var choices = new List<Button>();
        foreach (var label in ExerciseTypes)
        {
            var candidate = new Button();
            candidate.Clicked += (_, _) =>
            {
                exerciseType = label;
                foreach (var button in choices)
                    AppControls.StyleTile(button, button.Text, button == candidate);
            };
            AppControls.StyleTile(candidate, label, label == exerciseType);
            candidate.FontSize = 14;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            grid.Add(candidate, choices.Count);
            choices.Add(candidate);
        }

        return grid;
    }

    private async Task ChooseMuscleAsync()
    {
        if (categories.Count == 0)
        {
            await AppControls.ShowNoticeAsync(this, "No muscle groups available", "Return to the library and try again.");
            return;
        }

        var draft = selectedMuscle;
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10, ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) } };
        var cards = new List<Border>();
        var apply = AppControls.Action("Apply", () => Task.CompletedTask);
        apply.IsEnabled = draft is not null;
        for (var index = 0; index < categories.Count; index++)
        {
            var category = categories[index];
            var label = ExerciseLibraryPage.CategoryLabel(category);
            var title = Text(label);
            title.HorizontalTextAlignment = TextAlignment.Center;
            var card = Card(new ExerciseCategoryIcon(category), title);
            card.Stroke = new SolidColorBrush(category == draft ? KineticLogPage.Lime : KineticLogPage.Line);
            SemanticProperties.SetDescription(card, label);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                draft = category;
                apply.IsEnabled = true;
                foreach (var item in cards)
                    item.Stroke = new SolidColorBrush(item == card ? KineticLogPage.Lime : KineticLogPage.Line);
                SemanticScreenReader.Announce($"{label} selected");
            };
            card.GestureRecognizers.Add(tap);
            cards.Add(card);
            if (index % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(card, index % 2, index / 2);
        }

        if (await AppControls.ShowPanelAsync(this, "Choose muscle group", grid, apply, closeInHeader: true) && draft is not null)
        {
            selectedMuscle = draft;
            var label = ExerciseLibraryPage.CategoryLabel(draft);
            muscle.Text = $"{label}  ▾";
            SemanticProperties.SetDescription(muscle, $"Muscle group, {label}");
        }
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (string.IsNullOrWhiteSpace(name.Text) || selectedMuscle is not string category)
        {
            Results.Add(Text("Enter an exercise name and select a muscle group."));
            return;
        }

        var selectedEquipment = equipmentRequired ? equipment.SelectedItem as string : null;
        if (equipmentRequired && selectedEquipment is null)
        {
            Results.Add(Text("Choose equipment or select No."));
            return;
        }
        var saved = await api.PostAsync<MemberExerciseCreated>("api/exercise-library/custom",
            new CreateMemberExercise(name.Text, category, selectedEquipment, location, exerciseType, instructions.Text, image.Value));
        onSaved(category);
        var exercise = await api.GetAsync<ExerciseResponse>($"api/exercise-library/{saved.Id}");
        var navigation = Navigation;
        var logger = new LibraryExercisePage(api, exercise, await api.ReadSettingsAsync());
        await navigation.PushAsync(logger);
        navigation.RemovePage(this);
    }, "Could not save the exercise. Try again.");
}
