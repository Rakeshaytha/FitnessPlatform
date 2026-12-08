using FitnessPlatform.Contracts.Nutrition;

namespace FitnessPlatform.Mobile;

internal sealed class NutritionReviewPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly NutritionDraftOption draft;
    private readonly Guid? selectedProfessional;
    private readonly AppSelectionField professionals = new()
    {
        Title = "Choose a nutritionist",
        ItemDisplayBinding = new Binding(nameof(NutritionProfessionalOption.Name))
    };
    private readonly Switch shareProfile = new();
    private bool loaded;

    public NutritionReviewPage(MemberTrainingApi api, NutritionDraftOption draft, Guid? selectedProfessional = null) : base("Request nutrition review")
    {
        this.api = api;
        this.draft = draft;
        this.selectedProfessional = selectedProfessional;
        Body.Add(Text(draft.Plan.Name));
        Body.Add(professionals);
        Body.Add(new HorizontalStackLayout { Spacing = 10, Children = { Text("Share planning profile"), shareProfile } });
        Body.Add(Text("Sharing includes measurements, food allergies and dietary preferences."));
        Body.Add(Action("Reload nutritionists", LoadAsync));
        Body.Add(Action("Request review", RequestAsync));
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
        var options = await api.GetAsync<List<NutritionProfessionalOption>>("api/member/nutrition/professionals");
        var available = options.Where(item => item.Verified && item.Available).ToList();
        professionals.ItemsSource = available;
        if (selectedProfessional is Guid id)
            professionals.SelectedIndex = available.FindIndex(item => item.Id == id);
        Results.Children.Clear();
        if (available.Count == 0)
            Results.Add(Text("No verified nutritionists are currently available."));
        loaded = true;
    }, "Could not load nutritionists. Try again.");

    private Task RequestAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (professionals.SelectedItem is not NutritionProfessionalOption professional)
        {
            Results.Add(Text("Select a nutritionist."));
            return;
        }
        await api.PostAsync($"api/member/nutrition/drafts/{draft.Id}/review",
            new RequestNutritionReview(professional.Id, shareProfile.IsToggled));
        await Navigation.PopToRootAsync();
    }, "Could not request a review. The draft or nutritionist may no longer be available.");
}
