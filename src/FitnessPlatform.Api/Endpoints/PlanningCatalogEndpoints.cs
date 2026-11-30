using System.Security.Claims;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class PlanningCatalogEndpoints
{
    public static void MapPlanningCatalog(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/planning-catalog").RequireAuthorization(p => p.RequireRole("Admin"));
        admin.MapGet("/meals", async (FitnessPlatformDbContext db, CancellationToken ct) =>
            Results.Ok(await Meals(db.Set<MealTemplate>().AsNoTracking()).ToListAsync(ct)));
        admin.MapGet("/trainers", async (FitnessPlatformDbContext db, CancellationToken ct) =>
            Results.Ok(await Trainers(db.Set<TrainerListing>().AsNoTracking()).ToListAsync(ct)));
        admin.MapPut("/meals", SaveMealAsync);
        admin.MapPut("/trainers", SaveTrainerAsync);

        app.MapGet("/api/member/planning-suggestions", SuggestAsync)
            .RequireAuthorization(p => p.RequireRole("Member"));
    }

    private static IQueryable<MealTemplateOption> Meals(IQueryable<MealTemplate> query) =>
        query.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new MealTemplateOption(item.Id, item.Name, item.DietType, item.Cuisine, item.Schedule, item.Published));

    private static IQueryable<TrainerOption> Trainers(IQueryable<TrainerListing> query) =>
        query.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new TrainerOption(item.Id, item.Name, item.Specialties, item.ProfileUrl, item.Available));

    private static async Task<IResult> SaveMealAsync(MealTemplateOption input, FitnessPlatformDbContext db, CancellationToken ct)
    {
        if (!Valid(input.Name, 150) || !Valid(input.DietType, 50) || !Valid(input.Cuisine, 50) || !Valid(input.Schedule, 4000))
            return Results.BadRequest(new { Error = "Provide a name, diet type, cuisine and meal schedule within the field limits." });

        var items = db.Set<MealTemplate>();
        var item = input.Id == Guid.Empty ? new MealTemplate() : await items.FindAsync([input.Id], ct);
        if (item is null) return Results.NotFound();
        if (input.Id == Guid.Empty) items.Add(item);
        item.Name = input.Name.Trim();
        item.DietType = input.DietType.Trim();
        item.Cuisine = input.Cuisine.Trim();
        item.Schedule = input.Schedule.Trim();
        item.Published = input.Published;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SaveTrainerAsync(TrainerOption input, FitnessPlatformDbContext db, CancellationToken ct)
    {
        if (!Valid(input.Name, 150) || !Valid(input.Specialties, 500) || !Valid(input.ProfileUrl, 1000) ||
            !Uri.TryCreate(input.ProfileUrl.Trim(), UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps)
            return Results.BadRequest(new { Error = "Provide a name, specialties, and a public HTTPS profile or contact link." });

        var items = db.Set<TrainerListing>();
        var item = input.Id == Guid.Empty ? new TrainerListing() : await items.FindAsync([input.Id], ct);
        if (item is null) return Results.NotFound();
        if (input.Id == Guid.Empty) items.Add(item);
        item.Name = input.Name.Trim();
        item.Specialties = input.Specialties.Trim();
        item.ProfileUrl = link.AbsoluteUri;
        item.Available = input.Available;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SuggestAsync(HttpContext http, FitnessPlatformDbContext db, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
        var profile = await db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == userId, ct);
        if (profile is null) return Results.NotFound();

        var training = await db.WorkoutPreferences.AsNoTracking().SingleOrDefaultAsync(item => item.UserProfileId == profile.Id, ct);
        var diet = await db.DietaryPreferences.AsNoTracking().SingleOrDefaultAsync(item => item.UserProfileId == profile.Id, ct);
        var exerciseReview = !ConfirmedNone(profile.PlanningInjuries);
        var mealReview = !ConfirmedNone(profile.PlanningAllergies);

        List<PlanningExercise> exercises = [];
        if (!exerciseReview && training is not null)
        {
            exercises = await db.Exercises.AsNoTracking().Where(item => item.IsActive && item.ReviewStatus == "Approved" &&
                item.DifficultyLevel == training.ExperienceLevel &&
                (training.TrainingLocation == "Mixed" || item.TrainingLocation == training.TrainingLocation))
                .OrderBy(item => item.Name).ThenBy(item => item.Id)
                .Select(item => new PlanningExercise(item.Id, item.Name)).Take(12).ToListAsync(ct);
        }

        List<MealTemplateOption> meals = [];
        if (!mealReview && diet is not null)
        {
            var type = diet.DietType.ToUpperInvariant();
            var cuisine = diet.PreferredCuisine.ToUpperInvariant();
            meals = await Meals(db.Set<MealTemplate>().AsNoTracking().Where(item =>
                item.Published && item.DietType.ToUpper() == type && item.Cuisine.ToUpper() == cuisine)).Take(12).ToListAsync(ct);
        }
        var trainers = await Trainers(db.Set<TrainerListing>().AsNoTracking().Where(item => item.Available)).Take(30).ToListAsync(ct);
        return Results.Ok(new MemberPlanSuggestions(training?.TrainingLocation, exerciseReview, mealReview, exercises, meals, trainers));
    }

    private static bool Valid(string? value, int max) => value?.Trim() is { Length: > 0 } text && text.Length <= max;
    private static bool ConfirmedNone(string? value) => string.Equals(value?.Trim(), "None", StringComparison.OrdinalIgnoreCase);
}
