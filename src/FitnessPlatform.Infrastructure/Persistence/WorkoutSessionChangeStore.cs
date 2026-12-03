using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class WorkoutSessionChangeStore(FitnessPlatformDbContext db) : IWorkoutSessionChangeStore
{
    public Task<Guid?> GetMemberProfileIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserProfiles.AsNoTracking().Where(profile => profile.UserId == userId).Select(profile => (Guid?)profile.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<WorkoutSession?> FindSessionForChangeAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken) =>
        db.WorkoutSessions.AsTracking().AsSingleQuery().Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .SingleOrDefaultAsync(session => session.Id == sessionId && session.UserProfileId == profileId, cancellationToken);

    public Task<MemberWorkoutPlanAssignment?> FindOwnedAssignmentAsync(Guid profileId, Guid assignmentId, CancellationToken cancellationToken) =>
        db.MemberWorkoutPlanAssignments.AsNoTracking().Include(assignment => assignment.WorkoutPlan)
            .SingleOrDefaultAsync(assignment => assignment.Id == assignmentId && assignment.UserProfileId == profileId, cancellationToken);

    public Task<Exercise?> ReadMemberExerciseAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        db.Exercises.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id && item.IsActive &&
            (item.OwnerUserId == userId || (item.OwnerUserId == null && item.ReviewStatus == "Approved")), cancellationToken);

    public Task<WorkoutPlanDay?> FindAssignedDayAsync(Guid planId, Guid dayId, CancellationToken cancellationToken) =>
        db.WorkoutPlanDays.AsNoTracking().Include(day => day.Exercises).ThenInclude(exercise => exercise.Exercise)
            .SingleOrDefaultAsync(day => day.Id == dayId && day.WorkoutPlanId == planId, cancellationToken);

    private IQueryable<WorkoutSession> UnfinishedSessions(Guid profileId) =>
        db.WorkoutSessions.AsNoTracking().Where(session => session.UserProfileId == profileId &&
            (session.Status == WorkoutSessionStatuses.InProgress || session.Status == WorkoutSessionStatuses.Paused));

    public Task<UnfinishedWorkoutSession?> FindUnfinishedSessionAsync(Guid profileId, CancellationToken cancellationToken) =>
        UnfinishedSessions(profileId).Select(session => new UnfinishedWorkoutSession(session.Id, session.Status,
            session.WorkoutPlanName, session.WorkoutDayName, session.WorkoutDate, session.StartedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<WorkoutSession?> ReadActiveSessionAsync(Guid profileId, CancellationToken cancellationToken) =>
        UnfinishedSessions(profileId).AsSingleQuery().Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<WorkoutSession?> ReadOwnedSessionAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken) =>
        db.WorkoutSessions.AsNoTracking().AsSingleQuery().Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .Include(session => session.Exercises).ThenInclude(exercise => exercise.Exercise)
            .SingleOrDefaultAsync(session => session.Id == sessionId && session.UserProfileId == profileId, cancellationToken);

    public async Task AddSessionAsync(WorkoutSession session, CancellationToken cancellationToken)
    {
        db.WorkoutSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
    }

    public void AddSet(WorkoutSessionSet set) => db.WorkoutSessionSets.Add(set);
    public void RemoveSet(WorkoutSessionSet set) => db.WorkoutSessionSets.Remove(set);

    public async Task SaveChangeAsync(WorkoutSession session, byte[] requestedRowVersion, DateTime utcNow, CancellationToken cancellationToken)
    {
        session.UpdatedAtUtc = utcNow;
        var entry = db.Entry(session);
        // Regenerate the row version even when consecutive changes use the same clock value.
        entry.Property(item => item.UpdatedAtUtc).IsModified = true;
        entry.Property(item => item.RowVersion).OriginalValue = requestedRowVersion;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<(int Total, List<WorkoutSession> Sessions)> ReadHistoryAsync(Guid profileId,
        WorkoutSessionHistoryRequest request, CancellationToken cancellationToken)
    {
        var query = db.WorkoutSessions.AsNoTracking().Where(x =>
            x.UserProfileId == profileId &&
            (x.Status == WorkoutSessionStatuses.Completed || x.Status == WorkoutSessionStatuses.Cancelled) &&
            (!request.FromDate.HasValue || x.WorkoutDate >= request.FromDate.Value) &&
            (!request.ToDate.HasValue || x.WorkoutDate <= request.ToDate.Value) &&
            (request.Status == null || x.Status == request.Status) &&
            (!request.WorkoutPlanId.HasValue || x.WorkoutPlanId == request.WorkoutPlanId.Value));

        var total = await query.CountAsync(cancellationToken);
        var page = await query.OrderByDescending(x => x.WorkoutDate)
            .ThenByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id)
            .Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize)
            .Include(x => x.Exercises).ThenInclude(x => x.Sets)
            .Include(x => x.Exercises).ThenInclude(x => x.Exercise).AsSingleQuery()
            .ToListAsync(cancellationToken);
        return (total, page);
    }

    public Task<List<WorkoutPersonalRecordExerciseResponse>> ReadRecordExercisesAsync(Guid profileId, CancellationToken cancellationToken) =>
        CompletedExerciseHistory(profileId)
            .Where(x => x.Sets.Any(set => set.Status == WorkoutSessionSetStatuses.Completed))
            .Select(x => new { x.ExerciseId, ExerciseName = x.Exercise.Name })
            .Distinct()
            .OrderBy(x => x.ExerciseName).ThenBy(x => x.ExerciseId)
            .Select(x => new WorkoutPersonalRecordExerciseResponse(x.ExerciseId, x.ExerciseName))
            .ToListAsync(cancellationToken);

    public Task<WorkoutExercisePersonalRecordsResponse?> ReadPersonalRecordsAsync(Guid profileId, Guid exerciseId, CancellationToken cancellationToken) =>
        CompletedExerciseHistory(profileId).Where(x => x.ExerciseId == exerciseId)
            .SelectMany(x => x.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed))
            .GroupBy(x => x.WorkoutSessionExercise.ExerciseId)
            .Select(x => new WorkoutExercisePersonalRecordsResponse(
                x.Key,
                x.Max(set => set.ActualWeightKg),
                x.Max(set => set.ActualReps),
                x.Max(set => set.ActualDurationSeconds),
                x.Max(set => set.ActualDistanceMeters),
                x.Max(set => set.ActualWeightKg * set.ActualReps)))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<WorkoutSessionExercise?> ReadProgressionExerciseAsync(Guid profileId, Guid exerciseId, CancellationToken cancellationToken) =>
        CompletedExerciseHistory(profileId).Where(x => x.ExerciseId == exerciseId && x.WorkoutPlanExerciseId != null)
            .OrderByDescending(x => x.WorkoutSession.CompletedAtUtc)
            .ThenByDescending(x => x.CompletedAtUtc).ThenByDescending(x => x.Id)
            .Include(x => x.Sets)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<List<WorkoutRepBenchmark>> ReadRepBenchmarksAsync(Guid profileId, Guid[] exerciseIds, DateTime before, CancellationToken ct) =>
        CompletedExerciseHistory(profileId)
            .Where(exercise => exerciseIds.Contains(exercise.ExerciseId) && exercise.WorkoutSession.CompletedAtUtc < before)
            .SelectMany(exercise => exercise.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed &&
                set.SetType == WorkoutSessionSetTypes.Working && set.ActualReps > 0 && set.ActualWeightKg != null))
            .GroupBy(set => new { set.WorkoutSessionExercise.ExerciseId, set.ActualWeightKg })
            .Select(group => new WorkoutRepBenchmark(group.Key.ExerciseId, group.Key.ActualWeightKg!.Value,
                group.Max(set => set.ActualReps)!.Value))
            .ToListAsync(ct);

    public Task<List<WorkoutExerciseTrendPoint>> ReadExerciseTrendAsync(Guid profileId, Guid exerciseId, CancellationToken ct) =>
        CompletedExerciseHistory(profileId).Where(item => item.ExerciseId == exerciseId)
            .SelectMany(item => item.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed))
            .OrderByDescending(set => set.WorkoutSessionExercise.WorkoutSession.WorkoutDate)
            .ThenByDescending(set => set.CompletedAtUtc).ThenByDescending(set => set.SetNumber).ThenByDescending(set => set.Id)
            .Take(50)
            .Select(set => new WorkoutExerciseTrendPoint(set.WorkoutSessionExercise.WorkoutSession.WorkoutDate,
                set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, set.WorkoutSessionExercise.WorkoutPlanExerciseId != null))
            .ToListAsync(ct);

    public Task<List<WorkoutAnalyticsSet>> ReadAnalyticsAsync(Guid profileId, DateOnly from, DateOnly to, Guid? assignmentId, CancellationToken ct) =>
        CompletedExerciseHistory(profileId)
            .Where(exercise => exercise.WorkoutSession.WorkoutDate >= from && exercise.WorkoutSession.WorkoutDate <= to &&
                (!assignmentId.HasValue || exercise.WorkoutSession.MemberWorkoutPlanAssignmentId == assignmentId))
            .SelectMany(exercise => exercise.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed &&
                set.SetType == WorkoutSessionSetTypes.Working), (exercise, set) => new WorkoutAnalyticsSet(
                exercise.WorkoutSessionId, exercise.Id, exercise.WorkoutSession.WorkoutDate, exercise.WorkoutSession.WorkoutPlanId,
                exercise.WorkoutSession.WorkoutPlanName, exercise.ExerciseId, exercise.ExerciseName, exercise.MuscleGroup,
                exercise.Equipment, set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds))
            .ToListAsync(ct);

    public Task<List<AnalyticsAssignment>> ReadAnalyticsAssignmentsAsync(Guid profileId, DateOnly to, CancellationToken ct) =>
        db.MemberWorkoutPlanAssignments.AsNoTracking()
            .Where(item => item.UserProfileId == profileId && item.StartDate <= to)
            .Select(item => new AnalyticsAssignment(item.Id, item.WorkoutPlan.Name, item.StartDate, item.EndDate,
                item.WorkoutPlan.DaysPerWeek, item.WorkoutPlan.DurationWeeks))
            .ToListAsync(ct);

    public Task<List<AnalyticsPlanSession>> ReadAnalyticsPlanSessionsAsync(Guid profileId, DateOnly from, DateOnly to, CancellationToken ct) =>
        db.WorkoutSessions.AsNoTracking().Where(session => session.UserProfileId == profileId &&
            session.MemberWorkoutPlanAssignmentId.HasValue && session.Status == WorkoutSessionStatuses.Completed &&
            session.WorkoutDate >= from && session.WorkoutDate <= to)
            .Select(session => new AnalyticsPlanSession(session.MemberWorkoutPlanAssignmentId!.Value, session.WorkoutDate,
                session.Exercises.Count(), session.Exercises.Count(exercise => exercise.Status == WorkoutSessionExerciseStatuses.Completed)))
            .ToListAsync(ct);

    private IQueryable<WorkoutSessionExercise> CompletedExerciseHistory(Guid profileId) =>
        db.WorkoutSessionExercises.AsNoTracking().Where(exercise =>
            exercise.Status == WorkoutSessionExerciseStatuses.Completed &&
            exercise.WorkoutSession.UserProfileId == profileId &&
            exercise.WorkoutSession.Status == WorkoutSessionStatuses.Completed);
}
