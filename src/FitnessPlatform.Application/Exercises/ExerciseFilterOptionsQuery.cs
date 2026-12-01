using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.Exercises;

internal static class ExerciseFilterOptionsQuery
{
    public static async Task<ExerciseFilterOptions> LoadAsync(
        IExerciseCatalogStore store, IQueryable<Exercise> exercises, CancellationToken cancellationToken)
    {
        var categories = await store.ListAsync(exercises
            .Select(exercise => new
            {
                exercise.MuscleGroup,
                exercise.Equipment,
                exercise.DifficultyLevel,
                exercise.TrainingLocation,
                exercise.ExerciseType
            })
            .Distinct(), cancellationToken);

        return new(
            DistinctValues(categories.Select(exercise => exercise.MuscleGroup)),
            DistinctValues(categories.Select(exercise => exercise.Equipment)),
            DistinctValues(categories.Select(exercise => exercise.DifficultyLevel)),
            DistinctValues(categories.Select(exercise => exercise.TrainingLocation)))
        {
            ExerciseTypes = DistinctValues(categories.Select(exercise => exercise.ExerciseType).OfType<string>())
        };
    }

    private static string[] DistinctValues(IEnumerable<string> values) =>
        values.Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
