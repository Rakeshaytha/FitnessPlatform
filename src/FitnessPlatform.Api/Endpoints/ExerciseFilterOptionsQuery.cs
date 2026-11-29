using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class ExerciseFilterOptionsQuery
{
    public static async Task<ExerciseFilterOptions> LoadAsync(
        IQueryable<Exercise> exercises, CancellationToken cancellationToken)
    {
        var categories = await exercises
            .Select(exercise => new
            {
                exercise.MuscleGroup,
                exercise.Equipment,
                exercise.DifficultyLevel,
                exercise.TrainingLocation
            })
            .Distinct()
            .ToListAsync(cancellationToken);

        return new(
            DistinctValues(categories.Select(exercise => exercise.MuscleGroup)),
            DistinctValues(categories.Select(exercise => exercise.Equipment)),
            DistinctValues(categories.Select(exercise => exercise.DifficultyLevel)),
            DistinctValues(categories.Select(exercise => exercise.TrainingLocation)));
    }

    private static string[] DistinctValues(IEnumerable<string> values) =>
        values.Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
