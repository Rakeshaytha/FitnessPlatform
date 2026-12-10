using System.Data;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.WorkoutPlans;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class AdminTrainingStore(FitnessPlatformDbContext db) : IAdminTrainingStore
{
    public Task<WorkoutPlan?> FindAdminPlanAsync(Guid id, CancellationToken cancellationToken) =>
        db.WorkoutPlans.SingleOrDefaultAsync(plan => plan.Id == id && plan.OwnerProfileId == null, cancellationToken);

    public Task<WorkoutPlan?> ReadAdminPlanAsync(Guid id, CancellationToken cancellationToken) =>
        db.WorkoutPlans.AsNoTracking().FirstOrDefaultAsync(plan => plan.Id == id && plan.OwnerProfileId == null, cancellationToken);

    public Task<int> GetLatestVersionNumberAsync(Guid versionGroupId, CancellationToken cancellationToken) =>
        db.WorkoutPlans.Where(plan => plan.VersionGroupId == versionGroupId)
            .MaxAsync(plan => plan.VersionNumber, cancellationToken);

    public Task<List<WorkoutPlan>> ReadVersionsAsync(Guid versionGroupId, CancellationToken cancellationToken) =>
        db.WorkoutPlans.AsNoTracking().Where(plan => plan.VersionGroupId == versionGroupId && plan.OwnerProfileId == null)
            .OrderByDescending(plan => plan.VersionNumber).ToListAsync(cancellationToken);

    public Task<WorkoutPlan?> ReadVersionAsync(Guid versionGroupId, int versionNumber, CancellationToken cancellationToken) =>
        db.WorkoutPlans.AsNoTracking().FirstOrDefaultAsync(plan =>
            plan.VersionGroupId == versionGroupId && plan.VersionNumber == versionNumber && plan.OwnerProfileId == null, cancellationToken);

    public Task<List<WorkoutPlanExercise>> ListPlanExercisesAsync(List<Guid> dayIds, CancellationToken cancellationToken) =>
        db.WorkoutPlanExercises.AsNoTracking().Where(exercise => dayIds.Contains(exercise.WorkoutPlanDayId)).ToListAsync(cancellationToken);

    public void AddPlan(WorkoutPlan plan, List<WorkoutPlanDay> days)
    {
        db.WorkoutPlans.Add(plan);
        db.WorkoutPlanDays.AddRange(days);
    }

    public Task<List<WorkoutPlanDay>> ListPlanDaysAsync(Guid id, CancellationToken cancellationToken) =>
        db.WorkoutPlanDays.AsNoTracking().Where(day => day.WorkoutPlanId == id).ToListAsync(cancellationToken);

    public Task<List<Guid>> ListDaysWithExercisesAsync(List<Guid> dayIds, CancellationToken cancellationToken) =>
        db.WorkoutPlanExercises.AsNoTracking().Where(item => dayIds.Contains(item.WorkoutPlanDayId))
            .Select(item => item.WorkoutPlanDayId).Distinct().ToListAsync(cancellationToken);

    public Task<bool> HasPlanDaysAsync(Guid id, CancellationToken cancellationToken) =>
        db.WorkoutPlanDays.AnyAsync(day => day.WorkoutPlanId == id, cancellationToken);

    public Task<bool> ProfileExistsAsync(Guid profileId, CancellationToken cancellationToken) =>
        db.UserProfiles.AnyAsync(profile => profile.Id == profileId, cancellationToken);

    public Task<MemberWorkoutPlanAssignment?> FindActiveAssignmentAsync(Guid profileId, CancellationToken cancellationToken) =>
        db.MemberWorkoutPlanAssignments.FirstOrDefaultAsync(item => item.UserProfileId == profileId && item.Status == "Active",
            cancellationToken);

    public async Task<AdminTrainingResult> RunAssignmentTransactionAsync(Func<CancellationToken, Task<AdminTrainingResult>> operation,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var result = await operation(cancellationToken);
        if (result.Status == AdminTrainingStatus.Created)
            await transaction.CommitAsync(cancellationToken);

        return result;
    }

    public Task<MemberWorkoutPlanAssignment?> ReadActiveAssignmentAsync(Guid profileId, CancellationToken cancellationToken) =>
        db.MemberWorkoutPlanAssignments.AsNoTracking().Include(item => item.WorkoutPlan)
            .SingleOrDefaultAsync(item => item.UserProfileId == profileId && item.Status == "Active", cancellationToken);

    public Task<List<MemberWorkoutPlanAssignment>> ReadAssignmentHistoryAsync(Guid profileId, CancellationToken cancellationToken) =>
        db.MemberWorkoutPlanAssignments.AsNoTracking().Include(item => item.WorkoutPlan)
            .Where(item => item.UserProfileId == profileId)
            .OrderByDescending(item => item.AssignedAtUtc).ThenByDescending(item => item.Id).ToListAsync(cancellationToken);

    public void AddAssignment(MemberWorkoutPlanAssignment assignment) => db.MemberWorkoutPlanAssignments.Add(assignment);

    public Task<bool> HasAssignmentsAsync(Guid planId, CancellationToken cancellationToken) =>
        db.MemberWorkoutPlanAssignments.AnyAsync(assignment => assignment.WorkoutPlanId == planId, cancellationToken);

    public async Task<WorkoutPlanDay?> FindDayAsync(Guid dayId, CancellationToken cancellationToken) =>
        await db.WorkoutPlanDays.FindAsync([dayId], cancellationToken);

    public async Task<WorkoutPlanExercise?> FindExerciseAsync(Guid assignmentId, CancellationToken cancellationToken) =>
        await db.WorkoutPlanExercises.FindAsync([assignmentId], cancellationToken);

    public Task<bool> HasDayNumberAsync(Guid planId, int number, Guid? excludeId, CancellationToken cancellationToken) =>
        db.WorkoutPlanDays.AnyAsync(day => day.WorkoutPlanId == planId && day.DayNumber == number &&
            (!excludeId.HasValue || day.Id != excludeId), cancellationToken);

    public Task<bool> HasExerciseOrderAsync(Guid dayId, int order, Guid? excludeId, CancellationToken cancellationToken) =>
        db.WorkoutPlanExercises.AnyAsync(exercise => exercise.WorkoutPlanDayId == dayId && exercise.ExerciseOrder == order &&
            (!excludeId.HasValue || exercise.Id != excludeId), cancellationToken);

    public Task<List<WorkoutPlanDay>> LoadPlanDaysAsync(Guid planId, CancellationToken cancellationToken) =>
        db.WorkoutPlanDays.Where(day => day.WorkoutPlanId == planId).ToListAsync(cancellationToken);

    public Task<List<WorkoutPlanExercise>> LoadDayExercisesAsync(Guid dayId, CancellationToken cancellationToken) =>
        db.WorkoutPlanExercises.Where(exercise => exercise.WorkoutPlanDayId == dayId).ToListAsync(cancellationToken);

    public void AddDay(WorkoutPlanDay day) => db.WorkoutPlanDays.Add(day);
    public void RemoveDay(WorkoutPlanDay day) => db.WorkoutPlanDays.Remove(day);
    public void AddExercise(WorkoutPlanExercise exercise) => db.WorkoutPlanExercises.Add(exercise);
    public void AddExercises(IEnumerable<WorkoutPlanExercise> exercises) => db.WorkoutPlanExercises.AddRange(exercises);
    public void RemoveExercise(WorkoutPlanExercise exercise) => db.WorkoutPlanExercises.Remove(exercise);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);

    public async Task<AdminCatalogPage<AdminWorkoutPlanListItem>> ListCatalogAsync(string? search, bool? assignableOnly,
        bool? pendingApprovalOnly, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.WorkoutPlans.AsNoTracking().Where(plan => plan.OwnerProfileId == null);
        if (pendingApprovalOnly == true)
        {
            query = query.Where(x => x.IsLatestVersion && x.IsActive && x.ReviewStatus == "In Review");
        }

        if (assignableOnly == true)
        {
            query = query.Where(x => x.IsLatestVersion && x.IsActive && x.ReviewStatus == "Approved");
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.Name.Contains(term) || x.GoalCode.Contains(term));
        }

        var rows = await query.OrderBy(x => x.Name).ThenByDescending(x => x.VersionNumber).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(x => new AdminWorkoutPlanListItem(
                x.Id, x.Name, x.GoalCode, x.ReviewStatus, x.IsActive, x.IsLatestVersion, x.VersionNumber))
            .ToListAsync(cancellationToken);

        return new AdminCatalogPage<AdminWorkoutPlanListItem>(
            page, rows.Count > pageSize, rows.Take(pageSize).ToList());
    }

    public async Task<WorkoutPlanDetailResponse?> ReadDetailAsync(Guid planId, CancellationToken cancellationToken)
    {
        return await db.WorkoutPlans
            .AsNoTracking()
            .Where(p => p.Id == planId && p.OwnerProfileId == null)
            .Select(p => new WorkoutPlanDetailResponse
            {
                Id = p.Id,
                CoverPhoto = p.CoverPhoto,
                Name = p.Name,
                Description = p.Description,
                GoalCode = p.GoalCode,
                NutritionGoal = p.NutritionGoal,
                DietType = p.DietType,
                Cuisine = p.Cuisine,
                ExperienceLevel = p.ExperienceLevel,
                TrainingLocation = p.TrainingLocation,
                DaysPerWeek = p.DaysPerWeek,
                DurationWeeks = p.DurationWeeks,
                IsActive = p.IsActive,
                ReviewStatus = p.ReviewStatus,
                RejectionReason = p.RejectionReason,
                ReviewComment = p.ReviewComment,
                CreatedAtUtc = p.CreatedAtUtc,
                UpdatedAtUtc = p.UpdatedAtUtc,

                Days = db.WorkoutPlanDays
                    .Where(d => d.WorkoutPlanId == p.Id)
                    .OrderBy(d => d.DayNumber)
                    .Select(d => new WorkoutPlanDayDetailResponse
                    {
                        Id = d.Id,
                        WorkoutPlanId = d.WorkoutPlanId,
                        DayNumber = d.DayNumber,
                        Name = d.Name,
                        Description = d.Description,
                        IsRestDay = d.IsRestDay,
                        EstimatedDurationMinutes = d.EstimatedDurationMinutes,
                        AllowFreestyle = d.AllowFreestyle,

                        Exercises = db.WorkoutPlanExercises
                            .Where(e => e.WorkoutPlanDayId == d.Id)
                            .OrderBy(e => e.ExerciseOrder)
                            .Select(e => new WorkoutPlanExerciseDetailResponse
                            {
                                Id = e.Id,
                                WorkoutPlanDayId = e.WorkoutPlanDayId,
                                ExerciseId = e.ExerciseId,
                                ExerciseOrder = e.ExerciseOrder,
                                Sets = e.Sets,
                                Reps = e.Reps,
                                RestSeconds = e.RestSeconds,
                                DurationSeconds = e.DurationSeconds,
                                Notes = e.Notes,

                                ExerciseCode = db.Exercises
                                    .Where(x => x.Id == e.ExerciseId)
                                    .Select(x => x.Code)
                                    .FirstOrDefault() ?? string.Empty,

                                ExerciseName = db.Exercises
                                    .Where(x => x.Id == e.ExerciseId)
                                    .Select(x => x.Name)
                                    .FirstOrDefault() ?? string.Empty
                            })
                            .ToList()
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
    }
}
