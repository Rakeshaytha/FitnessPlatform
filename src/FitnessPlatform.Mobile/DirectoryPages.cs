using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class TrainerDirectoryPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry search = new() { Placeholder = "Name or specialty" };
    private bool loaded;

    private readonly bool requestPlan;

    public TrainerDirectoryPage(MemberTrainingApi api, bool requestPlan = false)
        : base(requestPlan ? "Create a tailored workout plan" : "Trainers")
    {
        this.api = api;
        this.requestPlan = requestPlan;
        if (requestPlan)
            Body.Add(Heading("Choose a fitness trainer"));
        var find = WorkoutIcon.Create("⌕", "Search trainers", () => LoadAsync(1, search.Text?.Trim() ?? ""), primary: true);
        find.BackgroundColor = KineticLogPage.Lime;
        if (find.Source is FontImageSource icon) icon.Color = KineticLogPage.Canvas;
        search.ReturnType = ReturnType.Search;
        search.Completed += async (_, _) => await LoadAsync(1, search.Text?.Trim() ?? "");
        FilledControl.RemoveUnderline(search);
        Body.Add(FilledControl.Surface(WorkoutIcon.Header(search, find)));
        AddResults();
        if (requestPlan)
        {
            Body.Add(Heading("Nutrition support (optional)"));
            var nutritionists = new VerticalStackLayout { Spacing = 8 };
            Body.Add(TextAction("Show available nutritionists", () => RunAsync(async () =>
            {
                var options = await api.GetAsync<List<NutritionProfessionalOption>>("api/member/nutrition/professionals");
                nutritionists.Children.Clear();
                foreach (var professional in options.Where(item => item.Verified && item.Available))
                {
                    nutritionists.Add(Card(Heading(professional.Name), Text(professional.Specialty),
                        TextAction("Request diet plan review", () => Navigation.PushAsync(new DietPlansPage(api, professional)))));
                }
                if (nutritionists.Children.Count == 0)
                    nutritionists.Add(Text("No verified nutritionists are available right now."));
            }, "Could not load nutritionists. Try again.")));
            Body.Add(nutritionists);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!loaded)
            await LoadAsync(1, "");
    }

    private Task LoadAsync(int page, string term) => RunAsync(async () =>
    {
        var result = await api.GetAsync<List<TrainerOption>>(
            $"api/v1/trainers?search={Uri.EscapeDataString(term)}&page={page}");
        Results.Children.Clear();
        if (result.Count == 0)
            Results.Add(Text("No available trainers matched your search."));
        foreach (var trainer in result)
        {
            var card = Card(Heading(trainer.Name), Text(trainer.Specialties));
            if (Uri.TryCreate(trainer.ProfileUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
            {
                card = Card(Heading(trainer.Name), Text(trainer.Specialties),
                    Action("Open trainer profile", () => RunAsync(async () =>
                    {
                        if (!await Browser.Default.OpenAsync(url))
                            throw new HttpRequestException("No browser is available.");
                    }, "Could not open the trainer profile.")));
            }
            if (requestPlan && card.Content is VerticalStackLayout actions)
                actions.Add(TextAction("Request a tailored plan", () => Navigation.PushAsync(new TrainerPlanRequestPage(api, trainer))));
            Results.Add(card);
        }
        if (page > 1)
            Results.Add(Action("Previous page", () => LoadAsync(page - 1, term)));
        if (result.Count >= 50)
            Results.Add(Action("Next page", () => LoadAsync(page + 1, term)));
        loaded = true;
    }, "Could not load trainers. Try searching again.");

}

internal sealed class NutritionistsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry search = new() { Placeholder = "Name or specialty" };
    private bool loaded;

    public NutritionistsPage(MemberTrainingApi api) : base("Nutritionists")
    {
        this.api = api;
        Body.Add(search);
        Body.Add(Action("Search nutritionists", LoadAsync));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!loaded)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        var result = await api.GetAsync<List<NutritionProfessionalOption>>(
            $"api/member/nutrition/professionals?search={Uri.EscapeDataString(search.Text?.Trim() ?? "")}");
        Results.Children.Clear();
        if (result.Count == 0)
            Results.Add(Text("No nutritionists matched your search."));
        foreach (var professional in result)
        {
            var details = string.Join(" · ", new[] { professional.Language, professional.Location, professional.Credential }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            var card = Card(Heading(professional.Name), Text(professional.Specialty), Text(details),
                Text(professional.Verified ? "Verified" : "Verification pending"));
            if (professional.Verified && professional.Available && card.Content is VerticalStackLayout actions)
                actions.Add(TextAction("Request diet plan review", () => Navigation.PushAsync(new DietPlansPage(api, professional))));
            Results.Add(card);
        }
        loaded = true;
    }, "Could not load nutritionists. Try searching again.");
}
