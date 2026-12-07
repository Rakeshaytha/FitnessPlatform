using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class MemberTrainingPlanStore(FitnessPlatformDbContext db) : IMemberTrainingPlanStore
{
    public async Task<AdminCatalogPage<MemberPlanOption>> SearchAsync(Guid profileId, MemberPlanSearch filter,
        int number, int size, CancellationToken ct)
    {
        var preferences = await GetDietaryPreferencesAsync(profileId, ct);
        var diet = preferences?.DietType.ToUpperInvariant();
        var cuisine = preferences?.PreferredCuisine.ToUpperInvariant();
        var hasPreferences = preferences is not null;
        var plans = AvailablePlans(db, profileId).AsNoTracking();
        if (filter.TemplatesOnly == true) plans = plans.Where(plan => plan.OwnerProfileId == null);
        if (filter.PersonalOnly == true) plans = plans.Where(plan => plan.OwnerProfileId == profileId);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            plans = plans.Where(plan => plan.Name.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(filter.TrainingLocation))
        {
            var location = filter.TrainingLocation.Trim().ToUpperInvariant();
            plans = plans.Where(plan => plan.TrainingLocation.ToUpper() == location);
        }

        if (!string.IsNullOrWhiteSpace(filter.MuscleGroup))
        {
            var group = filter.MuscleGroup.Trim().ToUpperInvariant();
            plans = plans.Where(plan => db.WorkoutPlanExercises.Any(item =>
                item.WorkoutPlanDay.WorkoutPlanId == plan.Id && item.Exercise.MuscleGroup.ToUpper() == group));
        }

        if (!string.IsNullOrWhiteSpace(filter.ExerciseType))
        {
            var type = filter.ExerciseType.Trim().ToUpperInvariant();
            plans = plans.Where(plan => db.WorkoutPlanExercises.Any(item =>
                item.WorkoutPlanDay.WorkoutPlanId == plan.Id && item.Exercise.ExerciseType != null &&
                item.Exercise.ExerciseType.ToUpper() == type));
        }

        if (filter.DaysPerWeek is int daysPerWeek)
            plans = plans.Where(plan => plan.DaysPerWeek == daysPerWeek);

        if (!string.IsNullOrWhiteSpace(filter.BodyPart))
        {
            var groups = ExerciseBodyRegion.MuscleGroups(filter.BodyPart);
            plans = plans.Where(plan => db.WorkoutPlanExercises.Any(item => item.WorkoutPlanDay.WorkoutPlanId == plan.Id &&
                groups.Contains(item.Exercise.MuscleGroup.Trim().ToLower())));
        }

        if (!string.IsNullOrWhiteSpace(filter.Equipment))
        {
            var equipment = filter.Equipment.Trim().ToUpperInvariant();
            plans = plans.Where(plan => !db.WorkoutPlanExercises.Any(item => item.WorkoutPlanDay.WorkoutPlanId == plan.Id &&
                item.Exercise.Equipment.Trim().ToUpper() != equipment && item.Exercise.Equipment.Trim().ToUpper() != "BODYWEIGHT"));
        }

        var options = plans.Select(plan => new
        {
            Plan = plan,
            Matches = hasPreferences && (plan.DietType != null || plan.Cuisine != null) &&
                (plan.DietType == null || plan.DietType.ToUpper() == diet) &&
                (plan.Cuisine == null || plan.Cuisine.ToUpper() == cuisine)
        });
        if (filter.MatchesDiet == true) options = options.Where(item => item.Matches);

        var page = await options.OrderByDescending(item => item.Matches).ThenBy(item => item.Plan.Name)
            .ThenBy(item => item.Plan.Id).Skip((number - 1) * size).Take(size + 1)
            .Select(item => item.Plan.Id).ToListAsync(ct);
        if (page.Count == 0)
            return new AdminCatalogPage<MemberPlanOption>(number, false, []);

        var pageIds = page.Take(size).ToArray();
        var rows = await options.Where(item => pageIds.Contains(item.Plan.Id))
            .Select(item => new MemberPlanOption(item.Plan.Id, item.Plan.Name, item.Plan.Description,
                item.Plan.DaysPerWeek, item.Plan.DurationWeeks, item.Plan.OwnerProfileId != null,
                item.Plan.NutritionGoal, item.Plan.DietType, item.Plan.Cuisine, item.Matches,
                db.MemberWorkoutPlanAssignments.Any(assignment => assignment.UserProfileId == profileId &&
                    assignment.WorkoutPlanId == item.Plan.Id &&
                    (assignment.Status == "Active" || assignment.Status == "Saved")))
            { TrainingLocation = item.Plan.TrainingLocation, CoverPhoto = item.Plan.CoverPhoto })
            .ToDictionaryAsync(item => item.Id, ct);
        return new AdminCatalogPage<MemberPlanOption>(number, page.Count > size,
            pageIds.Where(rows.ContainsKey).Select(id => rows[id]).ToList());
    }

    public async Task<List<WorkoutPlanDay>?> GetPreviewDaysAsync(Guid profileId, Guid planId, CancellationToken ct)
    {
        var allowed = AvailablePlans(db, profileId).Where(plan => plan.Id == planId);
        if (!await allowed.AnyAsync(ct)) return null;

        return await PlanDays().Where(day => allowed.Any(plan => plan.Id == day.WorkoutPlanId))
            .OrderBy(day => day.DayNumber).ToListAsync(ct);
    }

    public Task<List<MemberTrainingPlan>> ListAsync(Guid profileId, CancellationToken ct) =>
        TrainingAssignments(db, profileId).AsNoTracking()
            .OrderByDescending(item => item.Status == "Active").ThenBy(item => item.WorkoutPlan.Name).ThenBy(item => item.Id)
            .Select(item => new MemberTrainingPlan(item.Id, item.WorkoutPlanId, item.WorkoutPlan.Name, item.StartDate, item.Status)
            {
                ThumbnailUrl = item.WorkoutPlan.CoverPhoto ?? db.WorkoutPlanDays.Where(day => day.WorkoutPlanId == item.WorkoutPlanId && !day.IsRestDay)
                    .SelectMany(day => day.Exercises.Where(exercise => exercise.Exercise.ImageUrl != null && exercise.Exercise.ImageUrl != "")
                        .Select(exercise => new { day.DayNumber, exercise.ExerciseOrder, exercise.Exercise.ImageUrl }))
                    .OrderBy(exercise => exercise.DayNumber).ThenBy(exercise => exercise.ExerciseOrder)
                    .Select(exercise => exercise.ImageUrl).FirstOrDefault()
            })
            .ToListAsync(ct);

    public Task<MemberWorkoutPlanAssignment?> GetAssignmentAsync(Guid profileId, Guid assignmentId, CancellationToken ct) =>
        TrainingAssignments(db, profileId).AsNoTracking().Include(item => item.WorkoutPlan)
            .SingleOrDefaultAsync(item => item.Id == assignmentId, ct);

    public Task<List<WorkoutPlanDay>> GetPlanDaysAsync(Guid planId, CancellationToken ct) =>
        PlanDays().Where(day => day.WorkoutPlanId == planId).ToListAsync(ct);

    private IQueryable<WorkoutPlanDay> PlanDays() => db.WorkoutPlanDays.AsNoTracking()
        .Include(day => day.Exercises).ThenInclude(exercise => exercise.Exercise);

    public Task<UserProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);

    public Task<WorkoutPreference?> GetWorkoutPreferencesAsync(Guid profileId, CancellationToken cancellationToken) =>
        db.WorkoutPreferences.AsNoTracking().SingleOrDefaultAsync(item => item.UserProfileId == profileId, cancellationToken);

    public Task<DietaryPreference?> GetDietaryPreferencesAsync(Guid profileId, CancellationToken cancellationToken) =>
        db.DietaryPreferences.AsNoTracking().SingleOrDefaultAsync(item => item.UserProfileId == profileId, cancellationToken);

    public async Task<List<PlanningTrainingTemplate>> RecommendTemplatesAsync(WorkoutPreference training, CancellationToken ct,
        IReadOnlyCollection<string>? equipment)
    {
        var plans = db.WorkoutPlans.AsNoTracking().Where(plan => plan.OwnerProfileId == null && plan.IsActive &&
            plan.IsLatestVersion && plan.ReviewStatus == "Approved" && plan.ExperienceLevel == training.ExperienceLevel &&
            (training.TrainingLocation == "Mixed" || plan.TrainingLocation == training.TrainingLocation));
        var ordered = plans.OrderBy(plan => Math.Abs(plan.DaysPerWeek - training.DaysPerWeek)).ThenBy(plan => plan.Name).ThenBy(plan => plan.Id);
        if (equipment is null)
            return await ordered.Take(6).Select(plan => new PlanningTrainingTemplate(plan.Id, plan.Name, plan.DaysPerWeek, plan.DurationWeeks)).ToListAsync(ct);

        var shortlist = await ordered.Take(50).Select(plan => new
        {
            Template = new PlanningTrainingTemplate(plan.Id, plan.Name, plan.DaysPerWeek, plan.DurationWeeks),
            Requirements = db.WorkoutPlanExercises.Where(item => item.WorkoutPlanDay.WorkoutPlanId == plan.Id)
                .Select(item => item.Exercise.Equipment).ToList()
        }).ToListAsync(ct);
        var confirmed = equipment.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return shortlist.Where(item => item.Requirements.Count > 0 &&
            item.Requirements.All(requirements => ExerciseEquipment.Fits(requirements, confirmed)))
            .Take(6).Select(item => item.Template).ToList();
    }

    public Task<bool> IsPlanAvailableAsync(Guid profileId, Guid planId, CancellationToken cancellationToken) =>
        AvailablePlans(db, profileId).AnyAsync(plan => plan.Id == planId, cancellationToken);

    public Task<bool> HasTrainingAssignmentAsync(Guid profileId, Guid planId, CancellationToken cancellationToken) =>
        TrainingAssignments(db, profileId).AnyAsync(item => item.WorkoutPlanId == planId, cancellationToken);

    public async Task SavePlanAsync(WorkoutPlan plan, IReadOnlyCollection<WorkoutPlanDay> days, CancellationToken cancellationToken)
    {
        db.WorkoutPlans.Add(plan);
        db.WorkoutPlanDays.AddRange(days);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveAssignmentAsync(MemberWorkoutPlanAssignment assignment, CancellationToken cancellationToken)
    {
        db.MemberWorkoutPlanAssignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<WorkoutPlan> AvailablePlans(FitnessPlatformDbContext db, Guid profileId) =>
        db.WorkoutPlans.Where(plan => plan.IsActive && plan.IsLatestVersion &&
            (plan.OwnerProfileId == profileId || (plan.OwnerProfileId == null && plan.ReviewStatus == "Approved")));

    private static IQueryable<MemberWorkoutPlanAssignment> TrainingAssignments(FitnessPlatformDbContext db, Guid profileId) =>
        db.MemberWorkoutPlanAssignments.Where(item => item.UserProfileId == profileId &&
            (item.Status == "Active" || item.Status == "Saved"));
}
