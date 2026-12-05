using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Application.Exercises;

public static class ExerciseValidator
{
    public static string? Validate(SaveExerciseRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.MuscleGroup) ||
            string.IsNullOrWhiteSpace(request.Equipment) ||
            string.IsNullOrWhiteSpace(request.DifficultyLevel) ||
            string.IsNullOrWhiteSpace(request.TrainingLocation))
        {
            return "Required exercise fields are missing.";
        }

        if (request.Name.Trim().Length > 200 ||
            request.Description.Length > 2000 ||
            request.ExerciseType?.Trim().Length > 100 ||
            request.MuscleGroup.Trim().Length > 100 ||
            request.Equipment.Trim().Length > 100 ||
            request.DifficultyLevel.Trim().Length > 50 ||
            request.TrainingLocation.Trim().Length > 50 ||
            request.Instructions.Length > 4000 ||
            request.VideoUrl?.Length > 1000 ||
            request.GifUrl?.Length > 1000 || request.PrimaryMuscles?.Length > 250 || request.SecondaryMuscles?.Length > 250)
        {
            return "One or more fields exceed their maximum length.";
        }

        if (!string.IsNullOrWhiteSpace(request.ImageUrl) &&
            (PhotoReference.Display(request.ImageUrl.Trim()) is null) ||
            !string.IsNullOrWhiteSpace(request.EndImageUrl) && PhotoReference.Display(request.EndImageUrl.Trim()) is null)
        {
            return "Enter an HTTPS image URL.";
        }

        return null;
    }
}
