using FitnessPlatform.Contracts.Exercises;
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
        db.WorkoutSessions.AsTracking().AsSplitQuery().Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .Include(session => session.Exercises).ThenInclude(exercise => exercise.Exercise)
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
        UnfinishedSessions(profileId).AsSplitQuery().Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .Include(session => session.Exercises).ThenInclude(exercise => exercise.Exercise)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<WorkoutSession?> ReadOwnedSessionAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken) =>
        db.WorkoutSessions.AsNoTracking().AsSplitQuery().Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .Include(session => session.Exercises).ThenInclude(exercise => exercise.Exercise)
            .SingleOrDefaultAsync(session => session.Id == sessionId && session.UserProfileId == profileId, cancellationToken);

    public async Task<bool> HasMatchingHealthWorkoutAsync(Guid profileId, string activity, DateTime startUtc, DateTime endUtc, CancellationToken ct)
    {
        var nearby = await db.WorkoutSessions.AsNoTracking()
            .Where(session => session.UserProfileId == profileId && session.Status == WorkoutSessionStatuses.Completed &&
                session.CompletedAtUtc >= endUtc.AddSeconds(-30) && session.CompletedAtUtc <= endUtc.AddSeconds(30))
            .Select(session => new { session.WorkoutDayName, session.StartedAtUtc, session.CompletedAtUtc, session.TotalDurationSeconds })
            .ToListAsync(ct);
        return nearby.Any(session =>
        {
            if (WearableExercise.Activity(session.WorkoutDayName) != activity || session.CompletedAtUtc is not DateTime end)
                return false;
            var start = session.StartedAtUtc;
            if (start >= end && session.TotalDurationSeconds is > 0)
                start = end.AddSeconds(-session.TotalDurationSeconds.Value);
            return Math.Abs((startUtc - start).TotalSeconds) <= 30;
        });
    }

    public Task<List<SyncedWorkoutOption>> ReadUnusedHealthWorkoutsAsync(Guid profileId, DateOnly date,
        string activity, CancellationToken ct) =>
        db.WorkoutSessions.AsNoTracking().Where(session =>
            session.UserProfileId == profileId && session.WorkoutDate == date &&
            session.HealthSource != null && session.WorkoutDayName == activity &&
            session.Status == WorkoutSessionStatuses.Completed && session.TotalDurationSeconds > 0 &&
            !db.WorkoutSessionExercises.Any(exercise => exercise.ImportedWorkoutId == session.Id))
        .OrderByDescending(session => session.StartedAtUtc)
        .Select(session => new SyncedWorkoutOption(session.Id, session.HealthSource!, session.WorkoutDayName,
            session.StartedAtUtc, session.TotalDurationSeconds!.Value, session.HealthDistanceMeters))
        .ToListAsync(ct);

    public Task<WorkoutSessionExercise?> FindLinkedHealthExerciseAsync(Guid importedWorkoutId, CancellationToken ct) =>
        db.WorkoutSessionExercises.AsTracking().Include(item => item.Sets)
            .SingleOrDefaultAsync(item => item.ImportedWorkoutId == importedWorkoutId, ct);

    private IQueryable<WorkoutSession> WithoutConsumedImports(IQueryable<WorkoutSession> sessions) =>
        sessions.Where(session => session.HealthSource == null || !db.WorkoutSessionExercises.Any(exercise =>
            exercise.ImportedWorkoutId == session.Id && exercise.WorkoutSession.Status == WorkoutSessionStatuses.Completed));

    public async Task AddSessionAsync(WorkoutSession session, CancellationToken cancellationToken)
    {
        db.WorkoutSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> WasManualWorkoutDeletedAsync(Guid profileId, Guid sessionId, CancellationToken ct) =>
        db.Set<DeletedManualWorkout>().AnyAsync(item => item.EntryId == sessionId && item.UserProfileId == profileId, ct);

    public async Task DeleteManualWorkoutAsync(WorkoutSession session, CancellationToken ct)
    {
        db.WorkoutSessionSets.RemoveRange(session.Exercises.SelectMany(exercise => exercise.Sets));
        db.WorkoutSessionExercises.RemoveRange(session.Exercises);
        db.WorkoutSessions.Remove(session);
        db.Add(new DeletedManualWorkout { EntryId = session.Id, UserProfileId = session.UserProfileId });
        await db.SaveChangesAsync(ct);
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
        var query = WithoutConsumedImports(db.WorkoutSessions.AsNoTracking()).Where(x =>
            x.UserProfileId == profileId &&
            (x.Status == WorkoutSessionStatuses.Completed || x.Status == WorkoutSessionStatuses.Cancelled) &&
            (!request.FromDate.HasValue || x.WorkoutDate >= request.FromDate.Value) &&
            (!request.ToDate.HasValue || x.WorkoutDate <= request.ToDate.Value) &&
            (request.Status == null || x.Status == request.Status) &&
            (!request.WorkoutPlanId.HasValue || x.WorkoutPlanId == request.WorkoutPlanId.Value));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search;
            query = query.Where(session => session.WorkoutDayName.Contains(search) ||
                session.WorkoutPlanName.Contains(search) ||
                session.Exercises.Any(exercise => exercise.ExerciseName.Contains(search)));
        }
        if (request.CardioOnly)
            query = query.Where(session => session.HealthDistanceMeters > 0 ||
                session.Exercises.Any(exercise => exercise.Exercise.TrackingMode == "Cardio" ||
                    (exercise.Exercise.TrackingMode == null && (exercise.Exercise.ExerciseType == "Cardio" || exercise.MuscleGroup == "Cardio")) ||
                    exercise.Sets.Any(set => set.ActualDistanceMeters > 0)));

        var total = await query.CountAsync(cancellationToken);
        // Select the page before joining the exercise catalog and nested sets.
        var ids = await query.OrderByDescending(x => x.WorkoutDate)
            .ThenByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id)
            .Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize)
            .Select(x => x.Id).ToListAsync(cancellationToken);
        if (ids.Count == 0)
            return (total, []);

        var sessions = await db.WorkoutSessions.AsNoTracking()
            .Where(session => session.UserProfileId == profileId && ids.Contains(session.Id))
            .Include(session => session.Exercises).ThenInclude(exercise => exercise.Sets)
            .Include(session => session.Exercises).ThenInclude(exercise => exercise.Exercise)
            .AsSplitQuery().ToDictionaryAsync(session => session.Id, cancellationToken);
        var page = ids.Where(sessions.ContainsKey).Select(id => sessions[id]).ToList();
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

    public Task<List<WorkoutExerciseTrendPoint>> ReadExerciseTrendAsync(Guid profileId, Guid exerciseId, CancellationToken ct,
        DateOnly? from = null, DateOnly? to = null, Guid? assignmentId = null) =>
        CompletedExerciseHistory(profileId).Where(item => item.ExerciseId == exerciseId &&
            (!from.HasValue || item.WorkoutSession.WorkoutDate >= from) &&
            (!to.HasValue || item.WorkoutSession.WorkoutDate <= to) &&
            (!assignmentId.HasValue || item.WorkoutSession.MemberWorkoutPlanAssignmentId == assignmentId))
            .SelectMany(item => item.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed))
            .OrderByDescending(set => set.WorkoutSessionExercise.WorkoutSession.WorkoutDate)
            .ThenByDescending(set => set.CompletedAtUtc).ThenByDescending(set => set.SetNumber).ThenByDescending(set => set.Id)
            .Take(50)
            .Select(set => new WorkoutExerciseTrendPoint(set.WorkoutSessionExercise.WorkoutSession.WorkoutDate,
                set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, set.WorkoutSessionExercise.WorkoutPlanExerciseId != null))
            .ToListAsync(ct);

    public async Task<List<WorkoutAnalyticsSet>> ReadAnalyticsAsync(Guid profileId, DateOnly from, DateOnly to, Guid? assignmentId, CancellationToken ct)
    {
        var sets = await CompletedExerciseHistory(profileId)
            .Where(exercise => exercise.WorkoutSession.WorkoutDate >= from && exercise.WorkoutSession.WorkoutDate <= to &&
                (!assignmentId.HasValue || exercise.WorkoutSession.MemberWorkoutPlanAssignmentId == assignmentId))
            .SelectMany(exercise => exercise.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Completed &&
                set.SetType == WorkoutSessionSetTypes.Working), (exercise, set) => new WorkoutAnalyticsSet(
                exercise.WorkoutSessionId, exercise.Id, exercise.WorkoutSession.WorkoutDate, exercise.WorkoutSession.WorkoutPlanId,
                exercise.WorkoutSession.WorkoutPlanName, exercise.ExerciseId, exercise.ExerciseName, exercise.MuscleGroup,
                exercise.Equipment, set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds,
                exercise.Exercise.ExerciseType, exercise.Exercise.TrackingMode, exercise.ImportedHealthSource))
            .ToListAsync(ct);
        if (!assignmentId.HasValue)
        {
            var imported = await WithoutConsumedImports(db.WorkoutSessions.AsNoTracking()).Where(session => session.UserProfileId == profileId &&
                session.HealthSource != null && session.Status == WorkoutSessionStatuses.Completed &&
                session.WorkoutDate >= from && session.WorkoutDate <= to)
                .Select(session => new WorkoutAnalyticsSet(session.Id, Guid.Empty, session.WorkoutDate, null,
                    session.WorkoutPlanName, Guid.Empty, session.WorkoutDayName, "", "", null, null,
                    session.TotalDurationSeconds, "Cardio", "Cardio", session.HealthSource))
                .ToListAsync(ct);
            sets.AddRange(imported);
        }
        return sets;
    }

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
