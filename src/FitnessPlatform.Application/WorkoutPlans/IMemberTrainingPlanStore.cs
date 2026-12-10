using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public interface IMemberTrainingPlanStore
{
    Task<AdminCatalogPage<MemberPlanOption>> SearchAsync(Guid profileId, MemberPlanSearch filter, int page, int size, CancellationToken cancellationToken);
    Task<List<MemberPlanCategory>> GetCategoriesAsync(Guid profileId, CancellationToken ct);
    Task<List<WorkoutPlanDay>?> GetPreviewDaysAsync(Guid profileId, Guid planId, CancellationToken cancellationToken);
    Task<List<MemberTrainingPlan>> ListAsync(Guid profileId, CancellationToken cancellationToken);
    Task<MemberWorkoutPlanAssignment?> GetAssignmentAsync(Guid profileId, Guid assignmentId, CancellationToken cancellationToken);
    Task<List<WorkoutPlanDay>> GetPlanDaysAsync(Guid planId, CancellationToken cancellationToken);

    Task<UserProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken);
    Task<WorkoutPreference?> GetWorkoutPreferencesAsync(Guid profileId, CancellationToken cancellationToken);
    Task<DietaryPreference?> GetDietaryPreferencesAsync(Guid profileId, CancellationToken cancellationToken);
    Task<List<PlanningTrainingTemplate>> RecommendTemplatesAsync(WorkoutPreference training, CancellationToken ct, IReadOnlyCollection<string>? equipment);
    Task<bool> IsPlanAvailableAsync(Guid profileId, Guid planId, CancellationToken cancellationToken);
    Task<bool> HasTrainingAssignmentAsync(Guid profileId, Guid planId, CancellationToken cancellationToken);
    Task SavePlanAsync(WorkoutPlan plan, IReadOnlyCollection<WorkoutPlanDay> days, CancellationToken cancellationToken);
    Task SaveAssignmentAsync(MemberWorkoutPlanAssignment assignment, CancellationToken cancellationToken);
}
