namespace FitnessPlatform.Contracts.WorkoutSessions;

public static class WorkoutDayLogging
{
    public static int UnfinishedCount(WorkoutSessionDetailResponse workout) =>
        workout.Exercises.Count(exercise => exercise.Status is "Pending" or "InProgress");

    public static bool CanFinish(WorkoutSessionDetailResponse workout) =>
        workout.Exercises.Any(exercise => exercise.Status == "Completed" ||
            exercise.Status == "InProgress" && exercise.CompletedSets > 0);

    public static string FinishMessage(int unfinished) =>
        $"{unfinished} {(unfinished == 1 ? "exercise is" : "exercises are")} unfinished. " +
        "Logged sets will be saved.";

    public static string Status(WorkoutSessionExerciseResponse exercise) => exercise.Status switch
    {
        "Completed" => "Done",
        "Skipped" => "Skipped",
        "InProgress" when exercise.CompletedSets > 0 =>
            $"In progress · {exercise.CompletedSets} of {exercise.PlannedSets} sets logged",
        "InProgress" => "In progress",
        _ => "Not started"
    };
}
