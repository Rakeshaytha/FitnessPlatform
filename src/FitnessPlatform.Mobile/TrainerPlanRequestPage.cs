using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class TrainerPlanRequestPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly TrainerOption trainer;
    private readonly Label profile = new() { Text = "Loading your profile…" };
    private readonly Editor goals = new() { MaxLength = 500, AutoSize = EditorAutoSizeOption.TextChanges };
    private readonly AppSelectionField days = new() { Title = "Days per week", ItemsSource = Enumerable.Range(1, 7).ToList() };
    private readonly AppSelectionField location = new() { Title = "Training location", ItemsSource = new[] { "Home", "Gym", "Hybrid", "Outdoors" } };
    private readonly Entry equipment = new() { MaxLength = 300, Placeholder = "For example, dumbbells or no equipment" };
    private readonly Switch share = new();
    private readonly Button send;
    private bool loaded;

    internal TrainerPlanRequestPage(MemberTrainingApi api, TrainerOption trainer) : base("Request a tailored plan")
    {
        this.api = api;
        this.trainer = trainer;
        Body.Children.RemoveAt(0);
        share.OnColor = KineticLogPage.Lime;
        SemanticProperties.SetDescription(share, "Share these profile details with your trainer");
        Body.Add(Heading(trainer.Name));
        Body.Add(Card(Heading("From your profile"), profile, WorkoutIcon.Header(Text("Share these profile details with your trainer"), share)));
        Body.Add(Card(FilledControl.Field("Goals", goals), FilledControl.Field("Training days per week", days),
            FilledControl.Field("Workout location", location), FilledControl.Field("Equipment available (optional)", equipment)));
        Body.Add(Text("Your trainer receives your account email so they can reply."));
        AddResults();
        send = TextAction("Send Request", SubmitAsync);
        send.CornerRadius = 26;
        send.MinimumHeightRequest = 52;
        var layout = new Grid { RowDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
        var form = Content;
        Content = null;
        layout.Add(form);
        layout.Add(new Border { Padding = new Thickness(20, 8, 20, 12), StrokeThickness = 0,
            BackgroundColor = KineticLogPage.Canvas, Content = send }, 0, 1);
        Content = layout;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (loaded) return;
        await RunAsync(async () =>
        {
            var member = await api.GetOptionalAsync<UserProfileResponse>("api/profiles/me");
            var intake = await api.GetOptionalAsync<MemberPlanningIntake>("api/member/planning-intake/");
            var settings = await api.ReadSettingsAsync();
            profile.Text = $"Height · {Metric(member?.HeightCm, "cm")}\nWeight · {(member?.WeightKg is decimal kg ? settings.FormatWeight(kg) : "Not provided")}\nAllergies · {intake?.Allergies ?? "Not provided"}\nInjuries · {intake?.Injuries ?? "Not provided"}";
            loaded = true;
        }, "Profile details could not be loaded.");
        share.IsEnabled = loaded;
        if (!loaded)
            profile.Text = "Profile details unavailable.";
    }

    private Task SubmitAsync()
    {
        if (days.SelectedItem is not int count || location.SelectedItem is not string venue ||
            string.IsNullOrWhiteSpace(goals.Text))
        {
            Results.Children.Clear();
            Results.Add(Text("Enter your goals, training days, and workout location."));
            return Task.CompletedTask;
        }

        Results.Children.Clear();
        return RunAsync(async () =>
        {
            await api.PostAsync($"api/member/trainer-plan-requests/{trainer.Id}",
                new TrainerPlanRequest(goals.Text.Trim(), count, venue, equipment.Text?.Trim(), share.IsToggled));
            send.IsEnabled = false;
            Results.Add(Text($"Request sent. {trainer.Name} will reach out as soon as they are available."));
        }, "Could not send the request. Try again later.");
    }

    private static string Metric(decimal? value, string unit) => value is decimal measurement
        ? $"{measurement:0.##} {unit}" : "Not provided";
}
