using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.Nutrition;

public interface INutritionPlanningStore
{
    Task<IReadOnlyList<NutritionSample>> SearchAsync(string? cuisine, string? diet, int? minimum, int? maximum, int page, CancellationToken ct);
    Task<NutritionSample?> FindSampleAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<NutritionProfessionalOption>> ProfessionalsAsync(string? search, bool publicOnly, CancellationToken ct);
    Task<NutritionProfessional?> FindProfessionalAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<NutritionDraft>> DraftsAsync(Guid profileId, CancellationToken ct);
    Task<NutritionDraft?> FindDraftAsync(Guid id, Guid? profileId, CancellationToken ct);
    Task<IReadOnlyList<NutritionDraft>> ReviewsAsync(CancellationToken ct);
    void Add(object entity);
    Task SaveAsync(CancellationToken ct);
}

public sealed class NutritionPlanning(INutritionPlanningStore store, IMemberTrainingPlanStore members, TimeProvider clock)
{
    public async Task<NutritionIntake?> IntakeAsync(Guid user, CancellationToken ct)
    {
        var profile = await members.FindProfileAsync(user, ct);
        if (profile is null) return null;
        var diet = await members.GetDietaryPreferencesAsync(profile.Id, ct);
        return new(profile.HeightCm, profile.WeightKg, Bmi(profile.HeightCm, profile.WeightKg), profile.PlanningAllergies,
            diet?.PreferredCuisine, diet?.DietType, MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock));
    }

    public Task<IReadOnlyList<NutritionSample>> CatalogAsync(string? cuisine, string? diet, int page, CancellationToken ct) =>
        store.SearchAsync(cuisine?.Trim(), diet?.Trim(), null, null, page, ct);

    public async Task<NutritionSampleSearch?> SearchAsync(Guid user, string? cuisine, string? diet, int? minimum, int? maximum, int page, bool reviewOnly, CancellationToken ct)
    {
        var intake = await IntakeAsync(user, ct);
        if (intake is not { AdultEligible: true }) return null;
        var review = RequiresAllergyReview(intake.Allergies);
        return new(review && !reviewOnly ? [] : await store.SearchAsync(cuisine?.Trim(), diet?.Trim(), minimum, maximum, page, ct), review);
    }

    public async Task<IReadOnlyList<NutritionDraftOption>?> DraftsAsync(Guid user, CancellationToken ct)
    {
        var profile = await members.FindProfileAsync(user, ct);
        if (profile is null) return null;
        return (await store.DraftsAsync(profile.Id, ct)).Select(ToDraft).ToList();
    }

    public async Task<NutritionDraftOption?> SaveDraftAsync(Guid user, Guid sampleId, CancellationToken ct)
    {
        var profile = await members.FindProfileAsync(user, ct);
        if (profile is null || !MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock) ||
            await store.FindSampleAsync(sampleId, ct) is not { } sample)
            return null;

        var draft = new NutritionDraft
        {
            ProfileId = profile.Id, SampleId = sample.Id, Name = sample.Name, Cuisine = sample.Cuisine,
            DietType = sample.DietType, DailyCalories = sample.DailyCalories, Schedule = sample.Schedule,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        store.Add(draft);
        await store.SaveAsync(ct);
        return ToDraft(draft);
    }

    public async Task<bool> RequestAsync(Guid user, Guid draftId, RequestNutritionReview input, CancellationToken ct)
    {
        var profile = await members.FindProfileAsync(user, ct);
        if (profile is null || !MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock) ||
            await store.FindDraftAsync(draftId, profile.Id, ct) is not { Status: "Draft" } draft ||
            await store.FindProfessionalAsync(input.ProfessionalId, ct) is not { Verified: true, Available: true } professional)
            return false;

        draft.Professional = professional;
        draft.Status = "Review requested";
        draft.ShareProfile = input.ShareProfile;
        if (input.ShareProfile)
        {
            draft.SharedHeightCm = profile.HeightCm;
            draft.SharedWeightKg = profile.WeightKg;
            draft.SharedAllergies = profile.PlanningAllergies;
        }
        await store.SaveAsync(ct);
        return true;
    }

    public Task<IReadOnlyList<NutritionProfessionalOption>> ProfessionalsAsync(string? search, bool publicOnly, CancellationToken ct) =>
        store.ProfessionalsAsync(search?.Trim(), publicOnly, ct);

    public async Task<bool> SaveProfessionalAsync(NutritionProfessionalOption input, CancellationToken ct)
    {
        if (!Valid(input.Name, 150) || !Valid(input.Specialty, 300) || !Valid(input.Language, 100) ||
            !Valid(input.Location, 150) || !Valid(input.Credential, 300)) return false;
        var item = input.Id == Guid.Empty ? new NutritionProfessional() : await store.FindProfessionalAsync(input.Id, ct);
        if (item is null) return false;

        item.Name = input.Name.Trim();
        item.Specialty = input.Specialty.Trim();
        item.Language = input.Language.Trim();
        item.Location = input.Location.Trim();
        item.Credential = input.Credential.Trim();
        item.Verified = input.Verified;
        item.Available = input.Available;
        if (input.Id == Guid.Empty) store.Add(item);
        await store.SaveAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<NutritionReviewOption>> ReviewsAsync(CancellationToken ct) =>
        (await store.ReviewsAsync(ct)).Select(draft => new NutritionReviewOption(draft.Id, draft.Professional?.Name ?? "",
            ToSample(draft), draft.ShareProfile ? new(draft.SharedHeightCm, draft.SharedWeightKg,
                Bmi(draft.SharedHeightCm, draft.SharedWeightKg), draft.SharedAllergies, draft.Cuisine, draft.DietType, true) : null,
            draft.Status, draft.Feedback)).ToList();

    public async Task<bool> FinishReviewAsync(Guid id, string feedback, CancellationToken ct)
    {
        if (!Valid(feedback, 4000) || await store.FindDraftAsync(id, null, ct) is not { Status: "Review requested" } draft) return false;
        draft.Feedback = feedback.Trim();
        draft.Status = "Reviewed";
        await store.SaveAsync(ct);
        return true;
    }

    private static bool RequiresAllergyReview(string? allergies) => !string.Equals(allergies?.Trim(), "None", StringComparison.OrdinalIgnoreCase);
    private static bool Valid(string? text, int max) => text?.Trim() is { Length: > 0 } value && value.Length <= max;
    private static decimal? Bmi(decimal? height, decimal? weight) =>
        height is > 0 && weight is > 0 ? Math.Round(weight.Value / (height.Value * height.Value / 10000m), 1) : null;

    private static NutritionSample ToSample(NutritionDraft draft) =>
        new(draft.SampleId, draft.Name, draft.Cuisine, draft.DietType, draft.DailyCalories, draft.Schedule);
    private static NutritionDraftOption ToDraft(NutritionDraft draft) =>
        new(draft.Id, ToSample(draft), draft.ProfessionalId, draft.Professional?.Name, draft.Status, draft.ShareProfile, draft.Feedback);
}
