using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;

public sealed record OfflineTrainingPlan(string Name, int Version, OfflineTrainingDay[] Days)
{
    public Guid AssignmentId { get; init; }
    public Guid PlanId { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }

    public static OfflineTrainingPlan From(MemberWorkoutPlanDetailResponse plan) =>
        new(plan.Assignment.WorkoutPlanName, plan.Assignment.VersionNumber,
            plan.Days.OrderBy(day => day.DayNumber).Select(day =>
                new OfflineTrainingDay(day.DayNumber, day.Name, day.IsRestDay,
                    day.Exercises.Select(exercise =>
                    {
                        var mode = ExerciseLoggingDefaults.ResolveMode(exercise.ExerciseName, exercise.ExerciseType,
                            exercise.Equipment, exercise.TrackingMode, exercise.DurationSeconds);
                        return new OfflineTrainingExercise(exercise.ExerciseName, exercise.Sets, exercise.Reps, exercise.DurationSeconds)
                        {
                            Id = exercise.Id,
                            Mode = mode.ToString(),
                            ShowDistance = mode.ShowsDistance(exercise.Equipment)
                        };
                    }).ToArray()) { Id = day.Id }).ToArray())
        {
            AssignmentId = plan.Assignment.Id,
            PlanId = plan.Assignment.WorkoutPlanId,
            StartDate = plan.Assignment.StartDate,
            EndDate = plan.Assignment.EndDate
        };
}

public sealed record OfflineTrainingDay(int Number, string Name, bool IsRestDay, OfflineTrainingExercise[] Exercises)
{
    public Guid Id { get; init; }
}

public sealed record OfflineTrainingExercise(string Name, int Sets, int Reps, int? DurationSeconds)
{
    public Guid Id { get; init; }
    public string? Mode { get; init; }
    public bool ShowDistance { get; init; }
}
