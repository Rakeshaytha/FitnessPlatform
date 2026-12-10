using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Application.DietPlanning;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public sealed class MemberTrainingPlanService(
    IMemberTrainingPlanStore store, ExerciseCatalogLibraryService catalog, DietPlanningService diets, TimeProvider clock)
{
    public async Task<MemberPlanReadResult<AdminCatalogPage<MemberPlanOption>>> SearchAsync(Guid? userId,
        MemberPlanSearch filter, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        if (profile is null) return MissingProfile<AdminCatalogPage<MemberPlanOption>>();

        const int size = 20;
        var page = filter.Page ?? 1;
        if (page < 1 || page > int.MaxValue / size || filter.DaysPerWeek is < 1 or > 7)
            return new(MemberPlanReadStatus.Invalid, Error: "Choose a valid page and number of training days.");

        return new(MemberPlanReadStatus.Found, await store.SearchAsync(profile.Id, filter, page, size, ct));
    }

    public async Task<MemberPlanReadResult<List<MemberPlanCategory>>> CategoriesAsync(Guid? userId, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        return profile is null ? MissingProfile<List<MemberPlanCategory>>()
            : new(MemberPlanReadStatus.Found, await store.GetCategoriesAsync(profile.Id, ct));
    }

    public async Task<MemberPlanReadResult<List<WorkoutPlanDayDetailResponse>>> PreviewAsync(Guid? userId, Guid planId, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        if (profile is null) return MissingProfile<List<WorkoutPlanDayDetailResponse>>();
        var days = await store.GetPreviewDaysAsync(profile.Id, planId, ct);
        return days is null
            ? new(MemberPlanReadStatus.Missing, Error: "This plan is unavailable.")
            : new(MemberPlanReadStatus.Found, days.Select(MemberTrainingPlanMapper.MapWorkoutDayDetailResponse).ToList());
    }

    public async Task<MemberPlanReadResult<List<MemberTrainingPlan>>> ListAsync(Guid? userId, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        if (profile is null) return MissingProfile<List<MemberTrainingPlan>>();
        return new(MemberPlanReadStatus.Found, await store.ListAsync(profile.Id, ct));
    }

    public async Task<MemberPlanReadResult<MemberWorkoutPlanDetailResponse>> GetDetailsAsync(Guid? userId,
        Guid assignmentId, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        if (profile is null) return MissingProfile<MemberWorkoutPlanDetailResponse>();
        var assignment = await store.GetAssignmentAsync(profile.Id, assignmentId, ct);
        if (assignment is null) return new(MemberPlanReadStatus.Missing, Error: "This plan is unavailable.");

        var days = await store.GetPlanDaysAsync(assignment.WorkoutPlanId, ct);
        return new(MemberPlanReadStatus.Found, MemberTrainingPlanMapper.MapMemberWorkoutPlanDetailResponse(assignment, days));
    }

    private Task<UserProfile?> FindProfileAsync(Guid? userId, CancellationToken ct) =>
        userId is Guid id ? store.FindProfileAsync(id, ct) : Task.FromResult<UserProfile?>(null);

    private static MemberPlanReadResult<T> MissingProfile<T>() =>
        new(MemberPlanReadStatus.Missing, Error: "Create a member profile first.");

    public async Task<MemberPlanWriteResult> CreateAsync(Guid? userId, CreateWorkoutPlanRequest request, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        if (profile is null) return new(MemberPlanWriteStatus.Missing, "Create a member profile first.");
        if (!MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock)) return new(MemberPlanWriteStatus.AdultRequired);

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200 ||
            (request.Description?.Length ?? 0) > 2000 || request.DurationWeeks is < 1 or > 52 ||
            !WorkoutPlanDraft.ValidNutrition(request.NutritionGoal, request.DietType, request.Cuisine) ||
            request.Days is not { Count: >= 1 and <= 7 } days ||
            days.Any(day => day is null || !WorkoutPlanDraft.ValidInitialDay(day) || day.Exercises?.Count > 50) ||
            !days.Any(day => !day.IsRestDay) || days.Select(day => day.DayNumber).Distinct().Count() != days.Count)
        {
            return new(MemberPlanWriteStatus.Invalid, "Enter a plan name and duration, and add uniquely numbered days with valid exercises.");
        }

        var ids = days.SelectMany(day => day.Exercises ?? []).Select(exercise => exercise.ExerciseId).Distinct().ToList();
        if (!await catalog.AreAvailableAsync(ids, ct, userId))
        {
            return new(MemberPlanWriteStatus.Invalid, "Choose approved library exercises or your own custom exercises.");
        }

        var location = request.TrainingLocation?.Trim();
        if (!string.IsNullOrEmpty(location) && location is not ("Gym" or "Home" or "Mixed"))
            return new(MemberPlanWriteStatus.Invalid, "Choose Gym, Home or Mixed for training location.");
        var training = await store.GetWorkoutPreferencesAsync(profile.Id, ct);
        var diet = await store.GetDietaryPreferencesAsync(profile.Id, ct);
        var schedule = WorkoutPlanDraft.OptionalText(request.CustomMealSchedule);
        if (schedule?.Length > 4000 || (schedule is not null && request.MealTemplateId is not null))
            return new(MemberPlanWriteStatus.Invalid, "Choose a meal template or enter a custom meal plan up to 4,000 characters.");

        string? mealName = schedule is null ? null : "Custom diet plan";
        if (request.MealTemplateId is Guid templateId)
        {
            if (MemberPlanningEligibility.RequiresSafetyReview(profile.PlanningAllergies) || diet is null)
                return new(MemberPlanWriteStatus.Conflict, "Review your allergies and dietary preferences before choosing a suggested meal template.");
            var template = await diets.ResolvePublishedAsync(templateId, diet.DietType, diet.PreferredCuisine, ct);
            if (template is null)
                return new(MemberPlanWriteStatus.Conflict, "This meal template no longer matches your preferences.");
            schedule = template.Schedule;
            mealName = template.Name;
        }

        var plan = new WorkoutPlan
        {
            CoverPhoto = FitnessPlatform.Contracts.Exercises.PhotoReference.Display(request.CoverPhoto),
            OwnerProfileId = profile.Id,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? "",
            GoalCode = "GENERAL_FITNESS",
            ExperienceLevel = training?.ExperienceLevel ?? "Beginner",
            TrainingLocation = string.IsNullOrEmpty(location) ? training?.TrainingLocation ?? "Mixed" : location,
            DaysPerWeek = days.Count(day => !day.IsRestDay),
            DurationWeeks = request.DurationWeeks,
            ReviewStatus = "Personal",
            MealPlanName = mealName, MealSchedule = schedule,
            NutritionGoal = WorkoutPlanDraft.OptionalText(request.NutritionGoal),
            DietType = WorkoutPlanDraft.OptionalText(request.DietType ?? diet?.DietType),
            Cuisine = WorkoutPlanDraft.OptionalText(request.Cuisine ?? diet?.PreferredCuisine)
        };
        plan.VersionGroupId = plan.Id;
        var planDays = days.Select(source =>
        {
            var day = new WorkoutPlanDay
            {
                WorkoutPlanId = plan.Id, DayNumber = source.DayNumber,
                Name = source.Name.Trim(), Description = source.Description?.Trim() ?? "",
                IsRestDay = source.IsRestDay, AllowFreestyle = !source.IsRestDay && source.AllowFreestyle, EstimatedDurationMinutes = source.EstimatedDurationMinutes
            };
            day.Exercises = WorkoutPlanDraft.BuildExercises(day.Id, source.Exercises).ToList();
            return day;
        }).ToList();
        await store.SavePlanAsync(plan, planDays, ct);
        return new(MemberPlanWriteStatus.Created, PlanId: plan.Id);
    }

    public async Task<MemberPlanWriteResult> SelectAsync(Guid? userId, Guid planId, SelectMemberPlanRequest request, CancellationToken ct)
    {
        var profile = await FindProfileAsync(userId, ct);
        if (profile is null) return new(MemberPlanWriteStatus.Missing, "Create a member profile first.");
        if (!MemberPlanningEligibility.IsAdult(profile.DateOfBirth, clock)) return new(MemberPlanWriteStatus.AdultRequired);
        if (request.StartDate == default) return new(MemberPlanWriteStatus.Invalid, "Choose a start date.");
        if (!await store.IsPlanAvailableAsync(profile.Id, planId, ct)) return new(MemberPlanWriteStatus.Missing, "This plan is unavailable.");

        if (await store.HasTrainingAssignmentAsync(profile.Id, planId, ct))
            return new(MemberPlanWriteStatus.Saved);

        var now = DateTime.UtcNow;

        await store.SaveAssignmentAsync(new MemberWorkoutPlanAssignment
        {
            UserProfileId = profile.Id, WorkoutPlanId = planId, AssignedByUserId = profile.UserId,
            Status = "Saved", StartDate = request.StartDate, AssignedAtUtc = now, CreatedAtUtc = now, UpdatedAtUtc = now
        }, ct);
        return new(MemberPlanWriteStatus.Saved);
    }
}

public enum MemberPlanWriteStatus { Created, Saved, Invalid, Missing, Conflict, AdultRequired }

public sealed record MemberPlanWriteResult(MemberPlanWriteStatus Status, string? Error = null, Guid? PlanId = null);

public enum MemberPlanReadStatus { Found, Invalid, Missing }

public sealed record MemberPlanReadResult<T>(MemberPlanReadStatus Status, T? Value = default, string? Error = null);

public sealed record MemberPlanSearch(int? Page, bool? MatchesDiet, bool? TemplatesOnly, bool? PersonalOnly,
    string? Search, string? TrainingLocation, string? MuscleGroup, string? ExerciseType,
    string? BodyPart = null, string? Equipment = null, int? DaysPerWeek = null);
