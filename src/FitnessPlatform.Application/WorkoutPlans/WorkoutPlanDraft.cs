using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public static class WorkoutPlanDraft
{
    public static bool ValidInitialDay(CreateWorkoutPlanDayRequest day) =>
        day.DayNumber is >= 1 and <= 7 &&
        !string.IsNullOrWhiteSpace(day.Name) && day.Name.Trim().Length <= 150 &&
        (day.Description?.Length ?? 0) <= 1000 &&
        day.EstimatedDurationMinutes is null or (>= 0 and <= 300) &&
        (day.IsRestDay
            ? day.Exercises is null or { Count: 0 }
            : day.Exercises is { Count: > 0 } exercises &&
              exercises.All(x => x is not null && ValidInitialExercise(x)) &&
              exercises.Select(x => x.ExerciseId).Distinct().Count() == exercises.Count &&
              exercises.Select(x => x.ExerciseOrder).Distinct().Count() == exercises.Count);

    public static IEnumerable<WorkoutPlanExercise> BuildExercises(Guid dayId,
        List<AddWorkoutPlanExerciseRequest>? exercises) =>
        (exercises ?? []).Select(x => new WorkoutPlanExercise
        {
            Id = Guid.NewGuid(),
            WorkoutPlanDayId = dayId,
            ExerciseId = x.ExerciseId,
            ExerciseOrder = x.ExerciseOrder,
            Sets = x.Sets,
            Reps = x.Reps,
            RestSeconds = x.RestSeconds,
            DurationSeconds = x.DurationSeconds,
            Notes = x.Notes?.Trim() ?? ""
        });

    public static bool ValidInitialExercise(AddWorkoutPlanExerciseRequest request) =>
        request.ExerciseId != Guid.Empty &&
        request.ExerciseOrder >= 1 &&
        request.Sets is >= 1 and <= 20 &&
        request.Reps is >= 0 and <= 500 &&
        request.RestSeconds is >= 0 and <= 3600 &&
        request.DurationSeconds is null or (>= 1 and <= 14400) &&
        (request.Reps > 0 || request.DurationSeconds.HasValue) &&
        (request.Notes?.Length ?? 0) <= 1000;

    public static bool ValidNutrition(string? goal, string? diet, string? cuisine) =>
        (goal?.Length ?? 0) <= 80 && (diet?.Length ?? 0) <= 50 && (cuisine?.Length ?? 0) <= 50;

    public static string? OptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
