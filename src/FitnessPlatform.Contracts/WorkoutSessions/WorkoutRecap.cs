namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record WorkoutRecap(string ExerciseName, Guid ExerciseId, int[] Reps, decimal? WeightKg,
    int? NextReps)
{
    public static WorkoutRecap? From(WorkoutSessionDetailResponse workout)
    {
        if (workout.Session.Status != "Completed") return null;

        WorkoutRecap? observation = null;
        foreach (var exercise in workout.Exercises.OrderBy(exercise => exercise.ExerciseOrder))
        {
            if (exercise.Status != "Completed" || exercise.ImportedHealthSource is not null) continue;

            var sets = exercise.Sets.Where(set => set.Status == "Completed" && set.SetType == "Working" &&
                set.ActualReps is > 0 && set.ActualDistanceMeters is not > 0)
                .OrderBy(set => set.SetNumber).ToArray();
            if (sets.Length == 0) continue;

            var weight = sets[0].ActualWeightKg;
            var reps = sets.Where(set => set.ActualWeightKg == weight)
                .Select(set => set.ActualReps!.Value).ToArray();
            // Increase by one only when the member already demonstrated the target at the same load.
            int? next = reps.Skip(1).Any(rep => rep > reps[0]) && sets[0].Rpe is not >= 9
                ? reps[0] + 1 : null;
            var recap = new WorkoutRecap(exercise.ExerciseName, exercise.ExerciseId, reps, weight, next);
            if (next.HasValue) return recap;
            observation ??= recap;
        }

        return observation;
    }

    public static string TargetKey(Guid profileId, Guid exerciseId) =>
        $"reppath.recap-target.{profileId:N}.{exerciseId:N}";

    public string Evidence(Func<decimal, decimal> displayWeight, string unit) =>
        $"Logged reps: {string.Join(", ", Reps)}" +
        (WeightKg is > 0 ? $" at {displayWeight(WeightKg.Value):0.##} {unit}." : ".");

    public string? Target(Func<decimal, decimal> displayWeight, string unit) =>
        NextReps is int reps ? $"Try {reps} reps on your first working set" +
        (WeightKg is > 0 ? $" at {displayWeight(WeightKg.Value):0.##} {unit}." : ".") : null;
}
