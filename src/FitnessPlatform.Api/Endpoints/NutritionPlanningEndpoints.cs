using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.Nutrition;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Nutrition;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class NutritionPlanningEndpoints
{
    public static void MapNutritionPlanning(this IEndpointRouteBuilder app)
    {
        var member = app.MapGroup("/api/member/nutrition").RequireAuthorization(policy => policy.RequireRole("Member"));
        member.MapGet("/intake", (HttpContext http, NutritionPlanning service, CancellationToken ct) =>
            ForMember(http, async user => await service.IntakeAsync(user, ct) is { } intake ? Results.Ok(intake) : Results.NotFound()));
        member.MapGet("/samples", (string? cuisine, string? diet, int? minCalories, int? maxCalories, int? page, bool? reviewOnly,
            HttpContext http, NutritionPlanning service, CancellationToken ct) => ForMember(http, async user =>
        {
            var number = page ?? 1;
            if (number < 1 || number > int.MaxValue / 25 || minCalories is <= 0 or > 20000 ||
                maxCalories is <= 0 or > 20000 || minCalories > maxCalories)
                return Results.BadRequest(new { Error = "Enter a valid daily calorie range and page number." });
            return await service.SearchAsync(user, cuisine, diet, minCalories, maxCalories, number, reviewOnly == true, ct) is { } result
                ? Results.Ok(result) : Results.Conflict(new { Error = "Confirm your adult eligibility in My profile." });
        })).AddEndpointFilter<NutritionMarketCatalogFilter>().AddEndpointFilter<MarketPlanningFilter>();
        member.MapGet("/safe-meals", (string? cuisine, string? diet, HttpContext http,
            FitnessPlatformDbContext db, IAppPreferenceStore preferences, TimeProvider clock, CancellationToken ct) =>
            ForMember(http, async user =>
            {
                http.Response.Headers.CacheControl = "no-store";
                var profile = await db.UserProfiles.AsNoTracking()
                    .Where(p => p.UserId == user)
                    .Select(p => new { p.DateOfBirth, p.PlanningAllergies })
                    .SingleOrDefaultAsync(ct);
                if (profile is null || !MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock))
                    return MemberPlanningEligibilityHttpResult.AdultRequired();

                var safety = await preferences.ReadAsync<SafetyScreeningStatusResponse>(
                    MemberPlanningIntakeEndpoints.SafetyScreeningPreferenceKey, user, ct);
                if (safety?.NutritionPathwayStatus == SafetyPathwayStatuses.Hold)
                {
                    return Results.Json(new
                    {
                        Code = "SAFETY_NUTRITION_HOLD",
                        Error = "Personalized meal suggestions are currently held pending safety review.",
                        Guidance = safety.ReviewedGuidance
                    }, statusCode: StatusCodes.Status403Forbidden);
                }

                var exclusions = AllergenSafetyEvaluator.ParseExclusions(profile.PlanningAllergies);
                var query = db.Set<MealTemplate>().AsNoTracking().Where(m => m.Published);
                if (!string.IsNullOrWhiteSpace(cuisine))
                {
                    var c = cuisine.Trim();
                    query = query.Where(m => m.Cuisine == c);
                }
                if (!string.IsNullOrWhiteSpace(diet))
                {
                    var d = diet.Trim();
                    query = query.Where(m => m.DietType == d);
                }

                var meals = await query.OrderBy(m => m.Name).Take(50).ToListAsync(ct);
                var mealIds = meals.Select(m => m.Id).ToArray();
                var ingredientRows = mealIds.Length == 0
                    ? []
                    : await db.Set<MealTemplateIngredient>().AsNoTracking()
                        .Where(row => mealIds.Contains(row.MealTemplateId))
                        .Select(row => new { row.MealTemplateId, row.Ingredient.Name, row.Ingredient.AllergenInformation })
                        .ToListAsync(ct);
                var byMeal = ingredientRows
                    .GroupBy(r => r.MealTemplateId)
                    .ToDictionary(
                        g => g.Key,
                        g => (IReadOnlyList<IngredientAllergenInfo>)g.Select(r => new IngredientAllergenInfo(r.Name, r.AllergenInformation)).ToList());

                var eligible = new List<SafeMealCandidate>();
                var excludedAllergen = 0;
                var excludedUnknown = 0;

                foreach (var meal in meals)
                {
                    var ingredients = byMeal.GetValueOrDefault(meal.Id) ?? [];
                    var eval = AllergenSafetyEvaluator.EvaluateMeal(ingredients, exclusions);
                    switch (eval.Outcome)
                    {
                        case MealAllergenOutcome.Eligible:
                            eligible.Add(new SafeMealCandidate(
                                meal.Id, meal.Name, meal.Cuisine, meal.DietType, meal.DailyCalories, meal.Schedule, eval.DeclaredAllergens));
                            break;
                        case MealAllergenOutcome.ContainsExcludedAllergen:
                            excludedAllergen++;
                            break;
                        case MealAllergenOutcome.UnknownAllergenStatus:
                            excludedUnknown++;
                            break;
                    }
                }

                return Results.Ok(new SafeMealSearchResponse(
                    eligible,
                    exclusions,
                    excludedAllergen,
                    excludedUnknown,
                    eligible.Count == 0 ? AllergenSafetyEvaluator.ReviewedFallbackGuidance : null,
                    eligible.Count == 0 ? "/profile" : null));
            })).AddEndpointFilter<MarketPlanningFilter>();


        member.MapGet("/professionals", async (string? search, NutritionPlanning service, CancellationToken ct) =>
            Results.Ok(await service.ProfessionalsAsync(search, true, ct)));
        member.MapGet("/drafts", (HttpContext http, NutritionPlanning service, CancellationToken ct) =>
            ForMember(http, async user => await service.DraftsAsync(user, ct) is { } drafts ? Results.Ok(drafts) : Results.NotFound()));
        member.MapPost("/drafts", (SaveNutritionDraft input, HttpContext http, NutritionPlanning service, CancellationToken ct) =>
            ForMember(http, async user => await service.SaveDraftAsync(user, input.SampleId, ct) is { } draft
                ? Results.Ok(draft) : Results.Conflict(new { Error = "The sample is unavailable or your profile is incomplete." })))
            .AddEndpointFilter<NutritionMarketCatalogFilter>().AddEndpointFilter<MarketPlanningFilter>().AddEndpointFilter<SerializableTransactionFilter>();
        member.MapPost("/drafts/{id:guid}/review", (Guid id, RequestNutritionReview input, HttpContext http, NutritionPlanning service, CancellationToken ct) =>
            ForMember(http, async user => await service.RequestAsync(user, id, input, ct)
                ? Results.NoContent() : Results.Conflict(new { Error = "The draft or professional is unavailable for review." })))
            .AddEndpointFilter<MarketPlanningFilter>().AddEndpointFilter<SerializableTransactionFilter>();

        var catalog = app.MapGroup("/api/v1").WithTags("Nutrition catalogs")
            .RequireAuthorization(policy => policy.RequireRole("Admin", "Member"));
        catalog.MapGet("/nutrition-professionals", async (string? search, NutritionPlanning service, CancellationToken ct) =>
            Results.Ok(await service.ProfessionalsAsync(search, true, ct)));
        catalog.MapGet("/diet-templates", async (string? cuisine, string? diet, int? page,
            NutritionPlanning templates, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number < 1 || number > int.MaxValue / 25)
                return Results.BadRequest(new { Error = "Invalid page number." });
            return Results.Ok(await templates.CatalogAsync(cuisine, diet, number, ct));
        }).AddEndpointFilter<NutritionMarketCatalogFilter>();

        var admin = app.MapGroup("/api/v1/admin/nutrition-planning").RequireAuthorization(policy => policy.RequireRole("Admin"));
        admin.MapGet("/professionals", async (NutritionPlanning service, CancellationToken ct) =>
            Results.Ok(await service.ProfessionalsAsync(null, false, ct)));
        admin.MapPut("/professionals", async (NutritionProfessionalOption input, NutritionPlanning service, CancellationToken ct) =>
            await service.SaveProfessionalAsync(input, ct) ? Results.NoContent() :
                Results.BadRequest(new { Error = "Provide the name, specialties, language, location and verified credential reference." }));
        admin.MapGet("/reviews", async (NutritionPlanning service, CancellationToken ct) => Results.Ok(await service.ReviewsAsync(ct)));
        admin.MapPut("/reviews/{id:guid}", async (Guid id, CompleteNutritionReview input, NutritionPlanning service, CancellationToken ct) =>
            await service.FinishReviewAsync(id, input.Feedback, ct) ? Results.NoContent() :
                Results.BadRequest(new { Error = "Enter feedback for an open review request." }))
            .AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static Task<IResult> ForMember(HttpContext http, Func<Guid, Task<IResult>> action) =>
        Guid.TryParse(http.User.FindFirstValue("sub"), out var user) ? action(user) : Task.FromResult(Results.Unauthorized());
}
