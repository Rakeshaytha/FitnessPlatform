using System;
using System.Collections.Generic;
using System.Text;

namespace FitnessPlatform.Contracts.Exercises;

public class SaveExerciseRequest
{
    // Accepted for older clients. The API generates and preserves the stored exercise code.
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string? ExerciseType { get; set; }

    public string MuscleGroup { get; set; } = string.Empty;

    public string Equipment { get; set; } = string.Empty;

    public string DifficultyLevel { get; set; } = string.Empty;

    public string TrainingLocation { get; set; } = string.Empty;

    public string Instructions { get; set; } = string.Empty;

    public string? VideoUrl { get; set; }

    public string? GifUrl { get; set; }

    public string? ImageUrl { get; set; }
    public string? PrimaryMuscles { get; set; }
    public string? SecondaryMuscles { get; set; }
    public string? EndImageUrl { get; set; }
}
