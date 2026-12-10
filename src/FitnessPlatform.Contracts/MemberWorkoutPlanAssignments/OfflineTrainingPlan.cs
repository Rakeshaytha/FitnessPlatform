namespace FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;

public sealed record OfflineTrainingPlan(string Name, int Version, OfflineTrainingDay[] Days)
{
    public static OfflineTrainingPlan From(MemberWorkoutPlanDetailResponse plan) =>
        new(plan.Assignment.WorkoutPlanName, plan.Assignment.VersionNumber,
            plan.Days.OrderBy(day => day.DayNumber).Select(day =>
                new OfflineTrainingDay(day.DayNumber, day.Name, day.IsRestDay,
                    day.Exercises.Select(exercise => new OfflineTrainingExercise(exercise.ExerciseName,
                        exercise.Sets, exercise.Reps, exercise.DurationSeconds)).ToArray())).ToArray());
}

public sealed record OfflineTrainingDay(int Number, string Name, bool IsRestDay, OfflineTrainingExercise[] Exercises);

public sealed record OfflineTrainingExercise(string Name, int Sets, int Reps, int? DurationSeconds);
