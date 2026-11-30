using System.Security.Claims;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class MemberPlanBuilderEndpoints
{
    public static void MapMemberPlanBuilder(this RouteGroupBuilder group)
    {
        group.MapGet("/catalog", ListAsync);
        group.MapGet("/training", ListTrainingPlansAsync);
        group.MapGet("/training/{assignmentId:guid}", TrainingPlanDetailsAsync);
        group.MapGet("/{planId:guid}/preview", PreviewAsync);
        group.MapPost("/custom", CreateAsync).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapPost("/{planId:guid}/select", SelectAsync).AddEndpointFilter<SerializableTransactionFilter>();
    }

    private static IQueryable<WorkoutPlan> AvailablePlans(FitnessPlatformDbContext db, Guid profileId) =>
        db.WorkoutPlans.Where(plan => plan.IsActive && plan.IsLatestVersion &&
            (plan.OwnerProfileId == profileId || (plan.OwnerProfileId == null && plan.ReviewStatus == "Approved")));

    private static async Task<IResult> ListAsync(int? page, bool? matchesDiet, string? search, HttpContext http,
        FitnessPlatformDbContext db, CancellationToken ct)
    {
        var profile = await GetProfileAsync(http, db, ct);
        if (profile is null) return MissingProfile();

        const int size = 20;
        var number = page ?? 1;
        if (number < 1 || number > int.MaxValue / size)
            return Results.BadRequest(new { Error = "Invalid page number." });

        var preferences = await db.DietaryPreferences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserProfileId == profile.Id, ct);
        var diet = preferences?.DietType.ToUpperInvariant();
        var cuisine = preferences?.PreferredCuisine.ToUpperInvariant();
        var hasPreferences = preferences is not null;
        var plans = AvailablePlans(db, profile.Id).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            plans = plans.Where(plan => plan.Name.Contains(term));
        }

        var options = plans.Select(plan => new
        {
            Plan = plan,
            Matches = hasPreferences && (plan.DietType != null || plan.Cuisine != null) &&
                (plan.DietType == null || plan.DietType.ToUpper() == diet) &&
                (plan.Cuisine == null || plan.Cuisine.ToUpper() == cuisine)
        });
        if (matchesDiet == true) options = options.Where(item => item.Matches);

        var rows = await options.OrderByDescending(item => item.Matches).ThenBy(item => item.Plan.Name)
            .ThenBy(item => item.Plan.Id).Skip((number - 1) * size).Take(size + 1)
            .Select(item => new MemberPlanOption(item.Plan.Id, item.Plan.Name, item.Plan.Description,
                item.Plan.DaysPerWeek, item.Plan.DurationWeeks, item.Plan.OwnerProfileId != null,
                item.Plan.NutritionGoal, item.Plan.DietType, item.Plan.Cuisine, item.Matches,
                db.MemberWorkoutPlanAssignments.Any(assignment => assignment.UserProfileId == profile.Id &&
                    assignment.WorkoutPlanId == item.Plan.Id &&
                    (assignment.Status == "Active" || assignment.Status == "Saved")))).ToListAsync(ct);
        return Results.Ok(new AdminCatalogPage<MemberPlanOption>(number, rows.Count > size, rows.Take(size).ToList()));
    }

    private static async Task<IResult> PreviewAsync(Guid planId, HttpContext http,
        FitnessPlatformDbContext db, CancellationToken ct)
    {
        var profile = await GetProfileAsync(http, db, ct);
        if (profile is null) return MissingProfile();
        var allowed = AvailablePlans(db, profile.Id).Where(plan => plan.Id == planId);
        if (!await allowed.AnyAsync(ct)) return UnavailablePlan();

        var days = await db.WorkoutPlanDays.AsNoTracking()
            .Where(day => allowed.Any(plan => plan.Id == day.WorkoutPlanId))
            .Include(day => day.Exercises).ThenInclude(exercise => exercise.Exercise)
            .OrderBy(day => day.DayNumber).ToListAsync(ct);
        return Results.Ok(days.Select(MemberWorkoutPlanAssignmentEndpoints.MapWorkoutDayDetailResponse).ToList());
    }

    private static async Task<IResult> CreateAsync(CreateWorkoutPlanRequest request, HttpContext http,
        FitnessPlatformDbContext db, CancellationToken ct)
    {
        var profile = await GetProfileAsync(http, db, ct);
        if (profile is null) return MissingProfile();

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200 ||
            (request.Description?.Length ?? 0) > 2000 || request.DurationWeeks is < 1 or > 52 ||
            !WorkoutPlanEndpoints.ValidNutrition(request.NutritionGoal, request.DietType, request.Cuisine) ||
            request.Days is not { Count: >= 1 and <= 7 } days ||
            days.Any(day => day is null || !WorkoutPlanEndpoints.ValidInitialDay(day) || day.Exercises?.Count > 50) ||
            !days.Any(day => !day.IsRestDay) || days.Select(day => day.DayNumber).Distinct().Count() != days.Count)
        {
            return Results.BadRequest(new { Error = "Enter a plan name and duration, and add uniquely numbered days with valid exercises." });
        }

        var ids = days.SelectMany(day => day.Exercises ?? []).Select(exercise => exercise.ExerciseId).Distinct().ToList();
        if (await db.Exercises.CountAsync(exercise => ids.Contains(exercise.Id) &&
            exercise.IsActive && exercise.ReviewStatus == "Approved", ct) != ids.Count)
        {
            return Results.BadRequest(new { Error = "Choose active, approved exercises from the library." });
        }

        var training = await db.WorkoutPreferences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserProfileId == profile.Id, ct);
        var diet = await db.DietaryPreferences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserProfileId == profile.Id, ct);
        var schedule = WorkoutPlanEndpoints.OptionalText(request.CustomMealSchedule);
        if (schedule?.Length > 4000 || (schedule is not null && request.MealTemplateId is not null))
            return Results.BadRequest(new { Error = "Choose a meal template or enter a custom meal plan up to 4,000 characters." });

        string? mealName = schedule is null ? null : "Custom diet plan";
        if (request.MealTemplateId is Guid templateId)
        {
            if (!string.Equals(profile.PlanningAllergies, "None", StringComparison.OrdinalIgnoreCase) || diet is null)
                return Results.Conflict(new { Error = "Review your allergies and dietary preferences before choosing a suggested meal template." });
            var template = await db.Set<MealTemplate>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == templateId && item.Published, ct);
            if (template is null || !string.Equals(template.DietType, diet.DietType, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(template.Cuisine, diet.PreferredCuisine, StringComparison.OrdinalIgnoreCase))
                return Results.Conflict(new { Error = "This meal template no longer matches your preferences." });
            schedule = template.Schedule;
            mealName = template.Name;
        }

        var plan = new WorkoutPlan
        {
            OwnerProfileId = profile.Id,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? "",
            GoalCode = "GENERAL_FITNESS",
            ExperienceLevel = training?.ExperienceLevel ?? "Beginner",
            TrainingLocation = training?.TrainingLocation ?? "Mixed",
            DaysPerWeek = days.Count(day => !day.IsRestDay),
            DurationWeeks = request.DurationWeeks,
            ReviewStatus = "Personal",
            MealPlanName = mealName, MealSchedule = schedule,
            NutritionGoal = WorkoutPlanEndpoints.OptionalText(request.NutritionGoal),
            DietType = WorkoutPlanEndpoints.OptionalText(request.DietType ?? diet?.DietType),
            Cuisine = WorkoutPlanEndpoints.OptionalText(request.Cuisine ?? diet?.PreferredCuisine)
        };
        plan.VersionGroupId = plan.Id;
        db.WorkoutPlans.Add(plan);
        foreach (var source in days)
        {
            var day = new WorkoutPlanDay
            {
                Id = Guid.NewGuid(), WorkoutPlanId = plan.Id, DayNumber = source.DayNumber,
                Name = source.Name.Trim(), Description = source.Description?.Trim() ?? "",
                IsRestDay = source.IsRestDay, EstimatedDurationMinutes = source.EstimatedDurationMinutes
            };
            db.WorkoutPlanDays.Add(day);
            WorkoutPlanEndpoints.AddInitialExercises(db, day.Id, source.Exercises);
        }

        await db.SaveChangesAsync(ct);
        return Results.Json(new { plan.Id }, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> SelectAsync(Guid planId, SelectMemberPlanRequest request,
        HttpContext http, FitnessPlatformDbContext db, CancellationToken ct)
    {
        var profile = await GetProfileAsync(http, db, ct);
        if (profile is null) return MissingProfile();
        if (request.StartDate == default) return Results.BadRequest(new { Error = "Choose a start date." });
        var plan = await AvailablePlans(db, profile.Id).SingleOrDefaultAsync(item => item.Id == planId, ct);
        if (plan is null) return UnavailablePlan();

        if (await TrainingAssignments(db, profile.Id).AnyAsync(item => item.WorkoutPlanId == plan.Id, ct))
            return Results.NoContent();

        var now = DateTime.UtcNow;

        db.MemberWorkoutPlanAssignments.Add(new MemberWorkoutPlanAssignment
        {
            UserProfileId = profile.Id, WorkoutPlanId = plan.Id, AssignedByUserId = profile.UserId,
            Status = "Saved", StartDate = request.StartDate, AssignedAtUtc = now, CreatedAtUtc = now, UpdatedAtUtc = now
        });
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static IQueryable<MemberWorkoutPlanAssignment> TrainingAssignments(FitnessPlatformDbContext db, Guid profileId) =>
        db.MemberWorkoutPlanAssignments.Where(item => item.UserProfileId == profileId &&
            (item.Status == "Active" || item.Status == "Saved"));

    private static async Task<IResult> ListTrainingPlansAsync(HttpContext http, FitnessPlatformDbContext db, CancellationToken ct)
    {
        var profile = await GetProfileAsync(http, db, ct);
        if (profile is null) return MissingProfile();
        var plans = await TrainingAssignments(db, profile.Id).AsNoTracking()
            .OrderByDescending(item => item.Status == "Active").ThenBy(item => item.WorkoutPlan.Name).ThenBy(item => item.Id)
            .Select(item => new MemberTrainingPlan(item.Id, item.WorkoutPlanId, item.WorkoutPlan.Name, item.StartDate, item.Status))
            .ToListAsync(ct);
        return Results.Ok(plans);
    }

    private static async Task<IResult> TrainingPlanDetailsAsync(Guid assignmentId, HttpContext http,
        FitnessPlatformDbContext db, CancellationToken ct)
    {
        var profile = await GetProfileAsync(http, db, ct);
        if (profile is null) return MissingProfile();
        var assignment = await TrainingAssignments(db, profile.Id).AsNoTracking().Include(item => item.WorkoutPlan)
            .SingleOrDefaultAsync(item => item.Id == assignmentId, ct);
        if (assignment is null) return UnavailablePlan();

        var days = await db.WorkoutPlanDays.AsNoTracking().Where(day => day.WorkoutPlanId == assignment.WorkoutPlanId)
            .Include(day => day.Exercises).ThenInclude(exercise => exercise.Exercise).ToListAsync(ct);
        return Results.Ok(MemberWorkoutPlanAssignmentEndpoints.MapMemberWorkoutPlanDetailResponse(assignment, days));
    }

    private static IResult MissingProfile() => Results.NotFound(new { Error = "Create a member profile first." });
    private static IResult UnavailablePlan() => Results.NotFound(new { Error = "This plan is unavailable." });

    private static Task<UserProfile?> GetProfileAsync(HttpContext http, FitnessPlatformDbContext db, CancellationToken ct) =>
        Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)
            ? db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(profile => profile.UserId == userId, ct)
            : Task.FromResult<UserProfile?>(null);
}
