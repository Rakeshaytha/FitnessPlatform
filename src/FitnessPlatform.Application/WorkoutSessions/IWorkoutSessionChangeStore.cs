using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public interface IWorkoutSessionChangeStore
{
    Task<Guid?> GetMemberProfileIdAsync(Guid userId, CancellationToken cancellationToken);
    Task<WorkoutSession?> FindSessionForChangeAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken);
    Task<MemberWorkoutPlanAssignment?> FindOwnedAssignmentAsync(Guid profileId, Guid assignmentId, CancellationToken cancellationToken);
    Task<Exercise?> ReadMemberExerciseAsync(Guid id, Guid userId, CancellationToken cancellationToken);
    Task<WorkoutPlanDay?> FindAssignedDayAsync(Guid planId, Guid dayId, CancellationToken cancellationToken);
    Task<UnfinishedWorkoutSession?> FindUnfinishedSessionAsync(Guid profileId, CancellationToken cancellationToken);
    Task<WorkoutSession?> ReadActiveSessionAsync(Guid profileId, CancellationToken cancellationToken);
    Task<WorkoutSession?> ReadOwnedSessionAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken);
    Task<bool> HasMatchingHealthWorkoutAsync(Guid profileId, string activity, DateTime startUtc, DateTime endUtc,
        CancellationToken ct) => Task.FromResult(false);
    Task<List<SyncedWorkoutOption>> ReadUnusedHealthWorkoutsAsync(Guid profileId, DateOnly date, string activity, CancellationToken ct);
    Task<WorkoutSessionExercise?> FindLinkedHealthExerciseAsync(Guid importedWorkoutId, CancellationToken ct);
    Task AddSessionAsync(WorkoutSession session, CancellationToken cancellationToken);
    Task<bool> WasManualWorkoutDeletedAsync(Guid profileId, Guid sessionId, CancellationToken ct);
    Task DeleteManualWorkoutAsync(WorkoutSession session, CancellationToken ct);
    Task<(int Total, List<WorkoutSession> Sessions)> ReadHistoryAsync(Guid profileId, WorkoutSessionHistoryRequest request,
        CancellationToken cancellationToken);
    Task<List<WorkoutPersonalRecordExerciseResponse>> ReadRecordExercisesAsync(Guid profileId, CancellationToken cancellationToken);
    Task<WorkoutExercisePersonalRecordsResponse?> ReadPersonalRecordsAsync(Guid profileId, Guid exerciseId, CancellationToken cancellationToken);
    Task<WorkoutSessionExercise?> ReadProgressionExerciseAsync(Guid profileId, Guid exerciseId, CancellationToken cancellationToken);
    Task<List<WorkoutRepBenchmark>> ReadRepBenchmarksAsync(Guid profileId, Guid[] exerciseIds, DateTime before, CancellationToken ct);
    Task<List<WorkoutExerciseTrendPoint>> ReadExerciseTrendAsync(Guid profileId, Guid exerciseId, CancellationToken ct,
        DateOnly? from = null, DateOnly? to = null, Guid? assignmentId = null);
    Task<List<WorkoutAnalyticsSet>> ReadAnalyticsAsync(Guid profileId, DateOnly from, DateOnly to, Guid? assignmentId, CancellationToken ct);
    Task<List<AnalyticsAssignment>> ReadAnalyticsAssignmentsAsync(Guid profileId, DateOnly to, CancellationToken ct);
    Task<List<AnalyticsPlanSession>> ReadAnalyticsPlanSessionsAsync(Guid profileId, DateOnly from, DateOnly to, CancellationToken ct);
    void AddSet(WorkoutSessionSet set);
    void RemoveSet(WorkoutSessionSet set);
    Task SaveChangeAsync(WorkoutSession session, byte[] requestedRowVersion, DateTime utcNow, CancellationToken cancellationToken);
}

public sealed record WorkoutRepBenchmark(Guid ExerciseId, decimal WeightKg, int Reps);

public sealed record UnfinishedWorkoutSession(Guid Id, string Status, string WorkoutPlanName, string WorkoutDayName,
    DateOnly WorkoutDate, DateTime StartedAtUtc);
