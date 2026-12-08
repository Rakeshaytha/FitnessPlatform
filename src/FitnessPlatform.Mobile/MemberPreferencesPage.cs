using FitnessPlatform.Contracts;
using FitnessPlatform.Contracts.DietaryPreferences;
using FitnessPlatform.Contracts.FitnessGoals;
using FitnessPlatform.Contracts.Onboarding;
using FitnessPlatform.Contracts.WorkoutPreferences;

namespace FitnessPlatform.Mobile;

internal sealed class MemberPreferencesPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Guid profileId;
    private readonly VerticalStackLayout sections = new() { Spacing = 14 };
    private readonly Label progress = Text("");
    private readonly Button resumeSetup;
    private View? unfinishedSection;
    private bool loaded;

    public MemberPreferencesPage(MemberTrainingApi api, Guid profileId) : base("Member preferences")
    {
        this.api = api;
        this.profileId = profileId;
        Body.Add(Action("Reload preferences", LoadAsync));
        Body.Add(progress);
        resumeSetup = TextAction("Continue setup", async () =>
        {
            if (Content is ScrollView scroll && unfinishedSection is { } section)
                await scroll.ScrollToAsync(section, ScrollToPosition.Start, animated: true);
        });
        resumeSetup.IsVisible = false;
        Body.Add(resumeSetup);
        AddResults();
        Body.Add(sections);
    }

    private string ProfilePath => $"api/profiles/{profileId}";

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (AppControls.HasOpenPanel(this)) return;
        if (!loaded)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        var setup = await api.GetAsync<UserOnboardingResponse>($"{ProfilePath}/onboarding");
        var goals = await api.GetAsync<List<FitnessGoalResponse>>("api/fitness-goals/?activeOnly=true");
        var options = await api.GetAsync<List<MasterOptionResponse>>("api/v1/master-options/");
        sections.Children.Clear();
        var goalsSaved = setup.FitnessGoals.Count > 0;
        var trainingSaved = setup.WorkoutPreferences is not null;
        var dietSaved = setup.DietaryPreferences is not null;

        void ShowProgress()
        {
            var completed = (goalsSaved ? 1 : 0) + (trainingSaved ? 1 : 0) + (dietSaved ? 1 : 0);
            var nextSection = !goalsSaved ? 0 : !trainingSaved ? 1 : !dietSaved ? 2 : -1;
            unfinishedSection = nextSection >= 0 ? (View)sections.Children[nextSection] : null;
            progress.Text = $"{completed * 100.0 / 3:0}% complete · {completed} of 3 sections saved";
            resumeSetup.IsVisible = unfinishedSection is not null;
            resumeSetup.Text = nextSection switch
            {
                0 => "Continue to fitness goals",
                1 => "Continue to workout preferences",
                2 => "Continue to dietary preferences",
                _ => "Continue setup"
            };
        }

        var choices = new List<(int Id, CheckBox Checkbox)>();
        var goalRows = new List<View> { Heading("Fitness goals") };
        foreach (var goal in goals)
        {
            var check = new CheckBox { IsChecked = setup.FitnessGoals.Any(saved => saved.Id == goal.Id) };
            SemanticProperties.SetDescription(check, goal.Name);
            choices.Add((goal.Id, check));
            goalRows.Add(new HorizontalStackLayout { Children = { check, Text(goal.Name) } });
        }
        goalRows.Add(Action("Save goals", () => SaveAsync(async () =>
        {
            var selected = choices.Where(item => item.Checkbox.IsChecked).Select(item => item.Id).ToList();
            if (selected.Count == 0)
                return false;
            await api.PutAsync($"{ProfilePath}/fitness-goals", new AssignFitnessGoalsRequest { FitnessGoalIds = selected });
            goalsSaved = true;
            return true;
        }, ShowProgress, "Select at least one fitness goal.")));
        sections.Add(Card(goalRows.ToArray()));

        var training = setup.WorkoutPreferences;
        var location = OptionPicker(options, "training-location", "Training location", training?.TrainingLocation);
        var level = OptionPicker(options, "experience-level", "Experience level", training?.ExperienceLevel);
        var days = new Entry { Text = (training?.DaysPerWeek ?? 3).ToString(), Keyboard = Keyboard.Numeric };
        var minutes = new Entry { Text = (training?.SessionDurationMinutes ?? 45).ToString(), Keyboard = Keyboard.Numeric };
        sections.Add(Card(Heading("Workout preferences"), Text("Training location"), location, Text("Experience level"), level,
            Text("Days per week"), days, Text("Minutes per session"), minutes,
            Action("Save workout preferences", () => SaveAsync(async () =>
            {
                if (location.SelectedItem is not string place || level.SelectedItem is not string experience
                    || !int.TryParse(days.Text, out var dayCount) || dayCount is < 1 or > 7
                    || !int.TryParse(minutes.Text, out var duration) || duration is < 15 or > 180)
                    return false;
                await api.PutAsync($"{ProfilePath}/workout-preferences", new SaveWorkoutPreferenceRequest
                {
                    TrainingLocation = place, ExperienceLevel = experience, DaysPerWeek = dayCount, SessionDurationMinutes = duration
                });
                trainingSaved = true;
                return true;
            }, ShowProgress, "Choose a location and experience level. Enter 1–7 days and 15–180 minutes."))));

        var diet = setup.DietaryPreferences;
        var dietType = OptionPicker(options, "diet-type", "Diet type", diet?.DietType);
        var cuisine = OptionPicker(options, "cuisine", "Preferred cuisine", diet?.PreferredCuisine);
        var eggs = new Switch { IsToggled = diet?.IncludesEggs ?? false };
        var meat = new Switch { IsToggled = diet?.IncludesMeat ?? false };
        sections.Add(Card(Heading("Dietary preferences"), Text("Diet type"), dietType, Text("Preferred cuisine"), cuisine,
            new HorizontalStackLayout { Children = { Text("Include eggs"), eggs } },
            new HorizontalStackLayout { Children = { Text("Include meat"), meat } },
            Action("Save dietary preferences", () => SaveAsync(async () =>
            {
                if (dietType.SelectedItem is not string type || cuisine.SelectedItem is not string food)
                    return false;
                await api.PutAsync($"{ProfilePath}/dietary-preferences", new SaveDietaryPreferenceRequest
                {
                    DietType = type, PreferredCuisine = food, IncludesEggs = eggs.IsToggled, IncludesMeat = meat.IsToggled
                });
                dietSaved = true;
                return true;
            }, ShowProgress, "Choose a diet type and cuisine."))));
        ShowProgress();
        loaded = true;
    }, "Could not load preferences. Try again.");

    private Task SaveAsync(Func<Task<bool>> save, Action showProgress, string validation) => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (!await save())
        {
            Results.Add(Text(validation));
            return;
        }
        showProgress();
        Results.Add(Text("Preferences saved."));
    }, "Could not save preferences. Try again.");

    private static AppSelectionField OptionPicker(List<MasterOptionResponse> options, string category, string title, string? saved)
    {
        var values = options.Where(item => item.Category == category).Select(item => item.Value).ToList();
        return new AppSelectionField { Title = title, ItemsSource = values, SelectedItem = values.Find(value =>
            string.Equals(value, saved, StringComparison.OrdinalIgnoreCase)) };
    }
}
