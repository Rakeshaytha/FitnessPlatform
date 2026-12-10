using FitnessPlatform.Contracts.Nutrition;

namespace FitnessPlatform.Mobile;

internal sealed class DietPlansPage : MemberContentPage
{
    private const string NutritionPath = "api/member/nutrition";
    private readonly MemberTrainingApi api;
    private readonly Entry cuisine = new() { Placeholder = "Cuisine" };
    private readonly Entry diet = new() { Placeholder = "Diet type" };
    private readonly Entry minCalories = new() { Placeholder = "Minimum kcal/day", Keyboard = Keyboard.Numeric };
    private readonly Entry maxCalories = new() { Placeholder = "Maximum kcal/day", Keyboard = Keyboard.Numeric };

    private readonly NutritionProfessionalOption? reviewer;
    private readonly FlexLayout filterChips = FilterControls.ChipRow();

    public DietPlansPage(MemberTrainingApi api, NutritionProfessionalOption? reviewer = null) : base("Diet plans")
    {
        this.api = api;
        this.reviewer = reviewer;
        Body.Add(Text(reviewer is null ? "Browse sample meal plans for professional review." :
            $"Choose a sample or saved draft to share with {reviewer.Name} for review."));
        Body.Add(FilterControls.Trigger(EditFiltersAsync));
        Body.Add(filterChips);
        Body.Add(AppControls.Action("Find sample plans", SearchAsync));
        Body.Add(Action("My saved diet plans", ShowDraftsAsync));
        AddResults();
    }

    private async Task EditFiltersAsync()
    {
        Entry[] fields = [cuisine, diet, minCalories, maxCalories];
        var original = fields.Select(field => field.Text).ToArray();
        var panel = new VerticalStackLayout { Spacing = 8 };
        foreach (var field in fields)
        {
            field.TextColor = KineticLogPage.Ink;
            field.PlaceholderColor = KineticLogPage.Muted;

        }
        panel.Add(FilterControls.Field("Cuisine", cuisine));
        panel.Add(FilterControls.Field("Diet type", diet));
        var minimum = FilterControls.Field("Minimum kcal/day", minCalories);
        var maximum = FilterControls.Field("Maximum kcal/day", maxCalories);
        panel.Add(FilledControl.Columns(minimum, maximum));
        var reset = AppControls.Action("Reset", () =>
        {
            foreach (var field in fields) field.Text = "";
            return Task.CompletedTask;
        }, primary: false);
        var applied = false;
        try { applied = await FilterControls.ShowAsync(this, "Meal plan filters", panel, reset); }
        finally
        {
            foreach (var field in fields)
                if (field.Parent is Layout parent) parent.Remove(field);
            panel.Clear();
            if (!applied)
                for (var index = 0; index < fields.Length; index++) fields[index].Text = original[index];
        }
        if (applied) await SearchAsync();
    }

    private Task SearchAsync()
    {
        if (!ReadCalories(minCalories.Text, out var min) || !ReadCalories(maxCalories.Text, out var max) || min > max)
        {
            Results.Children.Clear();
            Results.Add(Text("Enter a valid daily calorie range."));
            return Task.CompletedTask;
        }
        FilterControls.ShowChips(filterChips, cuisine.Text?.Trim(), diet.Text?.Trim(),
            min.HasValue ? $"Min {min} kcal/day" : null, max.HasValue ? $"Max {max} kcal/day" : null);
        var query = $"cuisine={Uri.EscapeDataString(cuisine.Text?.Trim() ?? "")}"
            + $"&diet={Uri.EscapeDataString(diet.Text?.Trim() ?? "")}&reviewOnly=true";
        if (min.HasValue)
            query += $"&minCalories={min}";
        if (max.HasValue)
            query += $"&maxCalories={max}";
        return LoadSamplesAsync(query, 1);
    }

    private Task LoadSamplesAsync(string query, int page) => RunAsync(async () =>
    {
        var result = await api.GetAsync<NutritionSampleSearch>($"{NutritionPath}/samples?{query}&page={page}");
        Results.Children.Clear();
        if (result.AllergyReviewNeeded)
            Results.Add(Text("These samples are for professional review. Check ingredients and allergens before following any plan."));
        if (result.Items.Count == 0)
            Results.Add(Text("No sample plans matched these filters."));
        foreach (var sample in result.Items)
        {
            Results.Add(Card(Heading(sample.Name), Text(Summary(sample)),
                Action("View meal schedule", () => Navigation.PushAsync(new DietPlanDetailPage(api, sample, reviewer: reviewer)))));
        }
        if (page > 1)
            Results.Add(Action("Previous page", () => LoadSamplesAsync(query, page - 1)));
        if (result.Items.Count >= 25)
            Results.Add(Action("Next page", () => LoadSamplesAsync(query, page + 1)));
    }, "Could not load sample plans. Check your profile and try again.");

    private Task ShowDraftsAsync() => RunAsync(async () =>
    {
        var drafts = await api.GetAsync<List<NutritionDraftOption>>($"{NutritionPath}/drafts");
        Results.Children.Clear();
        if (drafts.Count == 0)
            Results.Add(Text("You have no saved diet plans."));
        foreach (var draft in drafts)
        {
            Results.Add(Card(Heading(draft.Plan.Name), Text(Summary(draft.Plan)), Text(draft.Status),
                Action("View meal schedule", () => Navigation.PushAsync(new DietPlanDetailPage(api, draft.Plan, draft, reviewer)))));
        }
    }, "Could not load your saved diet plans. Try again.");

    internal static string Summary(NutritionSample plan) => plan.DailyCalories is int calories
        ? $"{plan.Cuisine} · {plan.DietType} · {calories:N0} kcal/day"
        : $"{plan.Cuisine} · {plan.DietType}";

    private static bool ReadCalories(string? text, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!int.TryParse(text, out var parsed) || parsed is < 1 or > 20000)
            return false;

        value = parsed;
        return true;
    }
}

internal sealed class DietPlanDetailPage : MemberContentPage
{
    public DietPlanDetailPage(MemberTrainingApi api, NutritionSample plan, NutritionDraftOption? draft = null, NutritionProfessionalOption? reviewer = null) : base(plan.Name)
    {
        Body.Add(Text(DietPlansPage.Summary(plan)));
        Body.Add(Text("Review the schedule and ingredients with a nutrition professional."));
        Body.Add(Card(Heading("Meal schedule"), Text(plan.Schedule)));
        if (draft is null)
        {
            var save = new Button();
            WorkoutIcon.Apply(save, "→", "Save as draft");
            save.Clicked += async (_, _) => await RunAsync(async () =>
            {
                var saved = await api.PostAsync<NutritionDraftOption>("api/member/nutrition/drafts", new SaveNutritionDraft(plan.Id));
                if (reviewer is not null)
                    await Navigation.PushAsync(new NutritionReviewPage(api, saved, reviewer.Id));
                save.IsVisible = false;
                Results.Add(Text("Saved to My saved diet plans."));
            }, "Could not save this plan. Check your profile and try again.");
            Body.Add(save);
        }
        else
        {
            Body.Add(Text(draft.Status));
            if (draft.Status == "Draft")
                Body.Add(Action("Request professional review", () => Navigation.PushAsync(new NutritionReviewPage(api, draft, reviewer?.Id))));
            if (!string.IsNullOrWhiteSpace(draft.Feedback))
                Body.Add(Card(Heading("Professional feedback"), Text(draft.Feedback)));
        }
        AddResults();
    }
}
