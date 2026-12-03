using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class CreateMemberExercisePage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry name = new() { Placeholder = "Exercise name", MaxLength = 100 };
    private readonly Entry muscle = new() { Placeholder = "Muscle group", MaxLength = 50 };
    private readonly Entry equipment = new() { Placeholder = "Equipment", MaxLength = 50 };
    private readonly Picker location = new() { Title = "Training location", ItemsSource = new[] { "Gym", "Home", "Mixed" }, SelectedIndex = 2 };
    private readonly Picker type = new() { Title = "Exercise type", ItemsSource = new[] { "Strength", "Cardio", "Mobility" }, SelectedIndex = 0 };
    private readonly Editor instructions = new() { Placeholder = "Instructions (optional)", MaxLength = 1000, AutoSize = EditorAutoSizeOption.TextChanges };
    private readonly Entry image = new() { Placeholder = "Image URL (optional)", Keyboard = Keyboard.Url, MaxLength = 1000 };

    public CreateMemberExercisePage(MemberTrainingApi api) : base("Add custom exercise")
    {
        this.api = api;
        Body.Add(Text("This exercise is private to your account. You can log it or add it to your plans."));
        Body.Add(Card(name, muscle, equipment, Text("Training location"), location, Text("Exercise type"), type, instructions, image));
        Body.Add(WorkoutIcon.Header(Text("Save exercise"), WorkoutIcon.Create("✓", "Save exercise", SaveAsync, primary: true)));
        AddResults();
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(muscle.Text) ||
            string.IsNullOrWhiteSpace(equipment.Text) || location.SelectedItem is not string place || type.SelectedItem is not string kind)
        {
            Results.Add(Text("Enter an exercise name, muscle group and equipment, then choose a location and type."));
            return;
        }
        if (!string.IsNullOrWhiteSpace(image.Text) && (!Uri.TryCreate(image.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            Results.Add(Text("Enter an HTTPS image URL or leave it blank."));
            return;
        }

        var saved = await api.PostAsync<MemberExerciseCreated>("api/exercise-library/custom",
            new CreateMemberExercise(name.Text, muscle.Text, equipment.Text, place, kind, instructions.Text, image.Text));
        var exercise = await api.GetAsync<ExerciseResponse>($"api/exercise-library/{saved.Id}");
        var navigation = Navigation;
        var logger = new LibraryExercisePage(api, exercise, await api.ReadSettingsAsync());
        await navigation.PushAsync(logger);
        navigation.RemovePage(this);
    }, "Could not save the exercise. Try again.");
}
