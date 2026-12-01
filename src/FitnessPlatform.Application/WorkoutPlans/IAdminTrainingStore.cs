using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Application.WorkoutPlans;

public interface IAdminTrainingStore
{
    Task<AdminCatalogPage<AdminWorkoutPlanListItem>> ListCatalogAsync(string? search, bool? assignableOnly,
        bool? pendingApprovalOnly, int page, int pageSize, CancellationToken cancellationToken);
    Task<WorkoutPlanDetailResponse?> ReadDetailAsync(Guid planId, CancellationToken cancellationToken);
    Task<WorkoutPlan?> FindAdminPlanAsync(Guid id, CancellationToken cancellationToken);
    Task<WorkoutPlan?> ReadAdminPlanAsync(Guid id, CancellationToken cancellationToken);
    Task<int> GetLatestVersionNumberAsync(Guid versionGroupId, CancellationToken cancellationToken);
    Task<List<WorkoutPlan>> ReadVersionsAsync(Guid versionGroupId, CancellationToken cancellationToken);
    Task<WorkoutPlan?> ReadVersionAsync(Guid versionGroupId, int versionNumber, CancellationToken cancellationToken);
    Task<List<WorkoutPlanExercise>> ListPlanExercisesAsync(List<Guid> dayIds, CancellationToken cancellationToken);
    void AddPlan(WorkoutPlan plan, List<WorkoutPlanDay> days);
    Task<List<WorkoutPlanDay>> ListPlanDaysAsync(Guid id, CancellationToken cancellationToken);
    Task<List<Guid>> ListDaysWithExercisesAsync(List<Guid> dayIds, CancellationToken cancellationToken);
    Task<bool> HasPlanDaysAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> ProfileExistsAsync(Guid profileId, CancellationToken cancellationToken);
    Task<MemberWorkoutPlanAssignment?> FindActiveAssignmentAsync(Guid profileId, CancellationToken cancellationToken);
    Task<AdminTrainingResult> RunAssignmentTransactionAsync(Func<CancellationToken, Task<AdminTrainingResult>> operation,
        CancellationToken cancellationToken);
    Task<MemberWorkoutPlanAssignment?> ReadActiveAssignmentAsync(Guid profileId, CancellationToken cancellationToken);
    Task<List<MemberWorkoutPlanAssignment>> ReadAssignmentHistoryAsync(Guid profileId, CancellationToken cancellationToken);
    void AddAssignment(MemberWorkoutPlanAssignment assignment);
    Task<bool> HasAssignmentsAsync(Guid planId, CancellationToken cancellationToken);
    Task<WorkoutPlanDay?> FindDayAsync(Guid dayId, CancellationToken cancellationToken);
    Task<WorkoutPlanExercise?> FindExerciseAsync(Guid assignmentId, CancellationToken cancellationToken);
    Task<bool> HasDayNumberAsync(Guid planId, int number, Guid? excludeId, CancellationToken cancellationToken);
    Task<bool> HasExerciseOrderAsync(Guid dayId, int order, Guid? excludeId, CancellationToken cancellationToken);
    Task<List<WorkoutPlanDay>> LoadPlanDaysAsync(Guid planId, CancellationToken cancellationToken);
    Task<List<WorkoutPlanExercise>> LoadDayExercisesAsync(Guid dayId, CancellationToken cancellationToken);
    void AddDay(WorkoutPlanDay day);
    void RemoveDay(WorkoutPlanDay day);
    void AddExercise(WorkoutPlanExercise exercise);
    void AddExercises(IEnumerable<WorkoutPlanExercise> exercises);
    void RemoveExercise(WorkoutPlanExercise exercise);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
