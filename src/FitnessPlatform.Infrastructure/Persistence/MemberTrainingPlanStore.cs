using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class MemberTrainingPlanStore(FitnessPlatformDbContext db, MarketPublishingStore publishing) : IMemberTrainingPlanStore
{
    public async Task<AdminCatalogPage<MemberPlanOption>> SearchAsync(Guid profileId, MemberPlanSearch filter,
        int number, int size, CancellationToken ct)
    {
        var preferences = await GetDietaryPreferencesAsync(profileId, ct);
        var diet = preferences?.DietType.ToUpperInvariant();
        var cuisine = preferences?.PreferredCuisine.ToUpperInvariant();
        var hasPreferences = preferences is not null;
        var plans = AvailablePlans(profileId, await publishing.AllowsTemplatesAsync(profileId, ct)).AsNoTracking();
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
            plans = plans.Where(plan => plan.TrainingLocation.Trim().ToUpper() == location);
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
                item.Exercise.ExerciseType.Trim().ToUpper() == type));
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

        var totalRecords = await options.CountAsync(ct);
        var totalPages = (int)Math.Ceiling((double)totalRecords / size);
        var page = await options.OrderByDescending(item => item.Matches).ThenBy(item => item.Plan.Name)
            .ThenBy(item => item.Plan.Id).Skip((number - 1) * size).Take(size + 1)
            .Select(item => item.Plan.Id).ToListAsync(ct);
        if (page.Count == 0)
            return new AdminCatalogPage<MemberPlanOption>(number, false, []) { TotalPages = totalPages, TotalRecords = totalRecords };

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
        var tags = await ReadTagsAsync(pageIds, ct);
        return new AdminCatalogPage<MemberPlanOption>(number, page.Count > size,
            pageIds.Where(rows.ContainsKey).Select(id => rows[id] with { Tags = tags.GetValueOrDefault(id, []) }).ToList()) { TotalPages = totalPages, TotalRecords = totalRecords };
    }

    public async Task<List<MemberPlanCategory>> GetCategoriesAsync(Guid profileId, CancellationToken ct)
    {
        var published = AvailablePlans(profileId, await publishing.AllowsTemplatesAsync(profileId, ct))
            .AsNoTracking().Where(plan => plan.OwnerProfileId == null);
        var locations = await published.OrderBy(plan => plan.Id)
            .Select(plan => new { plan.TrainingLocation, plan.CoverPhoto }).ToListAsync(ct);
        var types = await db.WorkoutPlanExercises.AsNoTracking()
            .Where(row => published.Any(plan => plan.Id == row.WorkoutPlanDay.WorkoutPlanId) &&
                row.Exercise.ExerciseType != null && row.Exercise.ExerciseType.Trim() != "")
            .Select(row => new { PlanId = row.WorkoutPlanDay.WorkoutPlanId, Type = row.Exercise.ExerciseType!, Cover = row.Exercise.ImageUrl ?? row.WorkoutPlanDay.WorkoutPlan.CoverPhoto })
            .Distinct().ToListAsync(ct);
        return locations.Where(row => !string.IsNullOrWhiteSpace(row.TrainingLocation))
            .GroupBy(row => row.TrainingLocation.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new MemberPlanCategory($"{group.Key} training",
                group.Select(row => row.CoverPhoto).FirstOrDefault(url => !string.IsNullOrWhiteSpace(url)), TrainingLocation: group.Key) { PlanCount = group.Count() })
            .OrderBy(category => category.Name)
            .Concat(types.GroupBy(row => row.Type.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(group => new MemberPlanCategory(group.Key, group.Select(row => row.Cover)
                    .Where(url => !string.IsNullOrWhiteSpace(url)).OrderBy(url => url).FirstOrDefault(), WorkoutType: group.Key) { PlanCount = group.Select(row => row.PlanId).Distinct().Count() })
                .OrderBy(category => category.Name))
            .ToList();
    }

    public async Task<List<WorkoutPlanDay>?> GetPreviewDaysAsync(Guid profileId, Guid planId, CancellationToken ct)
    {
        var allowed = AvailablePlans(profileId, await publishing.AllowsTemplatesAsync(profileId, ct)).Where(plan => plan.Id == planId);
        if (!await allowed.AnyAsync(ct)) return null;

        return await PlanDays().Where(day => allowed.Any(plan => plan.Id == day.WorkoutPlanId))
            .OrderBy(day => day.DayNumber).ToListAsync(ct);
    }

    public async Task<List<MemberTrainingPlan>> ListAsync(Guid profileId, CancellationToken ct)
    {
        var plans = await TrainingAssignments(db, profileId).AsNoTracking()
            .OrderByDescending(item => item.Status == "Active").ThenBy(item => item.WorkoutPlan.Name).ThenBy(item => item.Id)
            .Select(item => new MemberTrainingPlan(item.Id, item.WorkoutPlanId, item.WorkoutPlan.Name, item.StartDate, item.Status)
            {
                DaysPerWeek = item.WorkoutPlan.DaysPerWeek,
                DurationWeeks = item.WorkoutPlan.DurationWeeks,
                TrainingLocation = item.WorkoutPlan.TrainingLocation,
                CompletedTrainingDays = item.Status == "Active"
                    ? db.WorkoutSessions.Where(session => session.MemberWorkoutPlanAssignmentId == item.Id &&
                        session.Status == "Completed" && session.WorkoutDate >= item.StartDate &&
                        session.WorkoutDate < item.StartDate.AddDays(item.WorkoutPlan.DurationWeeks * 7))
                        .Select(session => session.WorkoutDate).Distinct().Count()
                    : 0,
                ThumbnailUrl = item.WorkoutPlan.CoverPhoto ?? db.WorkoutPlanDays.Where(day => day.WorkoutPlanId == item.WorkoutPlanId && !day.IsRestDay)
                    .SelectMany(day => day.Exercises.Where(exercise => exercise.Exercise.ImageUrl != null && exercise.Exercise.ImageUrl != "")
                        .Select(exercise => new { day.DayNumber, exercise.ExerciseOrder, exercise.Exercise.ImageUrl }))
                    .OrderBy(exercise => exercise.DayNumber).ThenBy(exercise => exercise.ExerciseOrder)
                    .Select(exercise => exercise.ImageUrl).FirstOrDefault()
            })
            .ToListAsync(ct);

        if (plans.Count == 0) return plans;
        var tags = await ReadTagsAsync(plans.Select(plan => plan.WorkoutPlanId).Distinct().ToArray(), ct);
        return plans.Select(plan => plan with { Tags = tags.GetValueOrDefault(plan.WorkoutPlanId, []) }).ToList();
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> ReadTagsAsync(Guid[] planIds, CancellationToken ct)
    {
        var exercises = await db.WorkoutPlanExercises.AsNoTracking()
            .Where(row => planIds.Contains(row.WorkoutPlanDay.WorkoutPlanId))
            .Select(row => new { row.WorkoutPlanDay.WorkoutPlanId, row.Exercise.Equipment, row.Exercise.ExerciseType })
            .Distinct().ToListAsync(ct);
        return exercises.GroupBy(row => row.WorkoutPlanId).ToDictionary(group => group.Key, group =>
            (IReadOnlyList<string>)group.SelectMany(row => row.Equipment.Split(',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Concat(group.Select(row => row.ExerciseType).OfType<string>())
            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4).ToArray());
    }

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
        if (!await publishing.AllowsTemplatesAsync(training.UserProfileId, ct)) return [];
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

    public async Task<bool> IsPlanAvailableAsync(Guid profileId, Guid planId, CancellationToken cancellationToken) =>
        await AvailablePlans(profileId, await publishing.AllowsTemplatesAsync(profileId, cancellationToken))
            .AnyAsync(plan => plan.Id == planId, cancellationToken);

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

    private IQueryable<WorkoutPlan> AvailablePlans(Guid profileId, bool templatesPublished) =>
        db.WorkoutPlans.Where(plan => plan.IsActive && plan.IsLatestVersion &&
            (plan.OwnerProfileId == profileId || (templatesPublished && plan.OwnerProfileId == null && plan.ReviewStatus == "Approved")));

    private static IQueryable<MemberWorkoutPlanAssignment> TrainingAssignments(FitnessPlatformDbContext db, Guid profileId) =>
        db.MemberWorkoutPlanAssignments.Where(item => item.UserProfileId == profileId &&
            (item.Status == "Active" || item.Status == "Saved"));
}
