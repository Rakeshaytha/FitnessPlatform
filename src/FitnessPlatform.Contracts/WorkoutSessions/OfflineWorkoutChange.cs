namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record OfflineWorkoutChange(Guid SessionId, string RowVersion, Guid? ExerciseId = null,
    Guid? SetId = null, int? DurationSeconds = null)
{
    public bool IsDelete => ExerciseId is null;
    public string SessionPath => $"api/member/workout-sessions/{SessionId:D}";
    public string Path => IsDelete
        ? $"api/member/workout-sessions/manual/{SessionId:D}/delete"
        : $"{SessionPath}/exercises/{ExerciseId:D}/sets/{SetId:D}/duration";

    public bool AlreadyApplied(WorkoutSessionDetailResponse? current) => !IsDelete &&
        current?.Exercises.SingleOrDefault(exercise => exercise.Id == ExerciseId)?.Sets
            .SingleOrDefault(set => set.Id == SetId)?.ActualDurationSeconds == DurationSeconds;
}
