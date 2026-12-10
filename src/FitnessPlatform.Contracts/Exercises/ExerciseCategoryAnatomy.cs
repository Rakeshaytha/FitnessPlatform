namespace FitnessPlatform.Contracts.Exercises;

public static class ExerciseCategoryAnatomy
{
    public static string IconName(string category)
    {
        var icon = category.Trim().ToLowerInvariant() switch
        {
            "abdominals" or "abs" or "obliques" => "abs",
            "core" => "core",
            "core & back" => "coreback",
            "back" or "upper back" or "middle back" or "lower back" or "lats" or "traps" => "back",
            "biceps" or "arms" => "arm",
            "triceps" => "triceps",
            "forearms" => "forearms",
            "calves" => "calves",
            "cardio" or "cardio & full body" or "cardiovascular & full body" => "cardio",
            "full body" or "full-body" => "fullbody",
            "chest" or "pectorals" or "pecs" => "chest",
            "shoulders" or "deltoids" => "shoulders",
            "glutes" or "hip flexors" or "hips" or "hip rotators" or "abductors" => "hips",
            "quadriceps" or "quads" => "quad",
            "hamstrings" => "hamstrings",
            "adductors" => "adductors",
            "lower body" => "lowerbody",
            "legs" => "legs",
            "mobility" or "flexibility" => "mobility",
            _ => "training"
        };
        return $"exercise_category_{icon}";
    }
}
