using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class NutritionPlanningIntegrationTests
{
    [Fact]
    public async Task MemberCanFilterSamplesAndRequestPrivateReview()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        var person = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var second = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var staff = await WorkoutSessionTestData.CreateAdminAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(member, person.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, second.Email);
        await WorkoutSessionTestData.AuthenticateAsync(admin, staff.Email);

        const string route = "/api/member/nutrition";
        const string staffRoute = "/api/v1/admin/nutrition-planning";
        var suffix = Guid.NewGuid().ToString("N");
        var professional = new NutritionProfessionalOption(Guid.Empty, "Test " + suffix, "General nutrition", "English", "Dubai",
            "Private test reference", false, true);
        using var hidden = await admin.PutAsJsonAsync(staffRoute + "/professionals", professional);
        hidden.EnsureSuccessStatusCode();
        Assert.Empty((await member.GetFromJsonAsync<List<NutritionProfessionalOption>>($"{route}/professionals?search={suffix}"))!);
        var saved = Assert.Single((await admin.GetFromJsonAsync<List<NutritionProfessionalOption>>(staffRoute + "/professionals"))!,
            item => item.Name == professional.Name);
        using var verified = await admin.PutAsJsonAsync(staffRoute + "/professionals", saved with { Verified = true });
        verified.EnsureSuccessStatusCode();
        var visible = Assert.Single((await member.GetFromJsonAsync<List<NutritionProfessionalOption>>($"{route}/professionals?search={suffix}"))!);
        Assert.Empty(visible.Credential);

        var meal = new MealTemplateOption(Guid.Empty, "Test sample " + suffix, "Vegetarian", "Indian", "Monday Breakfast: Poha", true)
        { DailyCalories = 1783 };
        using var published = await admin.PutAsJsonAsync("/api/admin/planning-catalog/meals", meal);
        published.EnsureSuccessStatusCode();
        var intake = await member.GetFromJsonAsync<NutritionIntake>(route + "/intake");
        Assert.True(intake!.AdultEligible);
        using var allergies = await member.PutAsJsonAsync("/api/member/planning-intake", new MemberPlanningIntake("Peanuts", "None", null));
        allergies.EnsureSuccessStatusCode();

        var filters = $"{route}/samples?cuisine=Indian&diet=Vegetarian&minCalories=1783&maxCalories=1783";
        var blocked = await member.GetFromJsonAsync<NutritionSampleSearch>(filters);
        Assert.True(blocked!.AllergyReviewNeeded);
        Assert.Empty(blocked.Items);
        var reviewSamples = await member.GetFromJsonAsync<NutritionSampleSearch>(filters + "&reviewOnly=true");
        var sample = Assert.Single(reviewSamples!.Items, item => item.Name == meal.Name);
        using var draftResponse = await member.PostAsJsonAsync(route + "/drafts", new SaveNutritionDraft(sample.Id));
        draftResponse.EnsureSuccessStatusCode();
        var draft = (await draftResponse.Content.ReadFromJsonAsync<NutritionDraftOption>())!;

        using var forbidden = await other.PostAsJsonAsync($"{route}/drafts/{draft.Id}/review", new RequestNutritionReview(visible.Id, false));
        Assert.Equal(HttpStatusCode.Conflict, forbidden.StatusCode);
        using var requested = await member.PostAsJsonAsync($"{route}/drafts/{draft.Id}/review", new RequestNutritionReview(visible.Id, false));
        requested.EnsureSuccessStatusCode();
        var pending = Assert.Single((await admin.GetFromJsonAsync<List<NutritionReviewOption>>(staffRoute + "/reviews"))!, item => item.DraftId == draft.Id);
        Assert.Null(pending.SharedProfile);
        using var completed = await admin.PutAsJsonAsync($"{staffRoute}/reviews/{draft.Id}", new CompleteNutritionReview("Confirm portions at consultation."));
        completed.EnsureSuccessStatusCode();
        Assert.Equal("Reviewed", Assert.Single((await member.GetFromJsonAsync<List<NutritionDraftOption>>(route + "/drafts"))!).Status);
        Assert.Empty((await other.GetFromJsonAsync<List<NutritionDraftOption>>(route + "/drafts"))!);
    }
}
