using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public interface IWorkoutSessionChangeStore
{
    Task<Guid?> GetMemberProfileIdAsync(Guid userId, CancellationToken cancellationToken);
    Task<WorkoutSession?> FindSessionForChangeAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken);
    Task<MemberWorkoutPlanAssignment?> FindOwnedAssignmentAsync(Guid profileId, Guid assignmentId, CancellationToken cancellationToken);
    Task<Exercise?> ReadApprovedExerciseAsync(Guid id, CancellationToken cancellationToken);
    Task<WorkoutPlanDay?> FindAssignedDayAsync(Guid planId, Guid dayId, CancellationToken cancellationToken);
    Task<UnfinishedWorkoutSession?> FindUnfinishedSessionAsync(Guid profileId, CancellationToken cancellationToken);
    Task<WorkoutSession?> ReadActiveSessionAsync(Guid profileId, CancellationToken cancellationToken);
    Task<WorkoutSession?> ReadOwnedSessionAsync(Guid profileId, Guid sessionId, CancellationToken cancellationToken);
    Task AddSessionAsync(WorkoutSession session, CancellationToken cancellationToken);
    Task<(int Total, List<WorkoutSession> Sessions)> ReadHistoryAsync(Guid profileId, WorkoutSessionHistoryRequest request,
        CancellationToken cancellationToken);
    Task<List<WorkoutPersonalRecordExerciseResponse>> ReadRecordExercisesAsync(Guid profileId, CancellationToken cancellationToken);
    Task<WorkoutExercisePersonalRecordsResponse?> ReadPersonalRecordsAsync(Guid profileId, Guid exerciseId, CancellationToken cancellationToken);
    Task<WorkoutSessionExercise?> ReadProgressionExerciseAsync(Guid profileId, Guid exerciseId, CancellationToken cancellationToken);
    Task<List<WorkoutExerciseTrendPoint>> ReadExerciseTrendAsync(Guid profileId, Guid exerciseId, CancellationToken ct);
    void AddSet(WorkoutSessionSet set);
    void RemoveSet(WorkoutSessionSet set);
    Task SaveChangeAsync(WorkoutSession session, byte[] requestedRowVersion, DateTime utcNow, CancellationToken cancellationToken);
}

public sealed record UnfinishedWorkoutSession(Guid Id, string Status, string WorkoutPlanName, string WorkoutDayName,
    DateOnly WorkoutDate, DateTime StartedAtUtc);
