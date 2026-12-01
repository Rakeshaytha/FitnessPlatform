namespace FitnessPlatform.Mobile;

internal sealed class MemberNutritionPage : MemberContentPage
{
    public MemberNutritionPage(MemberTrainingApi api) : base("Nutrition")
    {
        Body.Add(Card(Heading("Diet plans"), Text("Browse sample meal schedules and view saved plans."),
            MemberNavigationTile.Create("▤", "Explore diet plans", () => Navigation.PushAsync(new DietPlansPage(api)))));
        Body.Add(Card(Heading("Nutritionists"), Text("Find a professional to review your meal plan."),
            MemberNavigationTile.Create("◎", "Find a nutritionist", () => Navigation.PushAsync(new NutritionistsPage(api)))));
    }
}
