namespace FitnessPlatform.Contracts.Exercises;

public sealed record ExerciseDiscoveryQuery(string? Search = null, string? Location = null, string? BodyPart = null,
    string? MuscleGroup = null, string? WorkoutType = null, string? Equipment = null, bool FavouritesOnly = false,
    string? Difficulty = null, bool WearableOnly = false, string? SupportingMuscle = null)
{
    public string ToQueryString()
    {
        var values = new (string Key, string? Value)[]
        {
            ("supportingMuscle", SupportingMuscle), ("search", Search), ("trainingLocation", Location), ("bodyPart", BodyPart),
            ("muscleGroup", MuscleGroup), ("exerciseType", WorkoutType), ("equipment", Equipment),
            ("favouritesOnly", FavouritesOnly ? "true" : null), ("difficultyLevel", Difficulty), ("wearableOnly", WearableOnly ? "true" : null)
        };
        return string.Concat(values.Where(item => !string.IsNullOrWhiteSpace(item.Value))
            .Select(item => $"&{item.Key}={Uri.EscapeDataString(item.Value!.Trim())}"));
    }
}
