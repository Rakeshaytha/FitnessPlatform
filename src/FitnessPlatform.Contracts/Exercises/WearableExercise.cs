namespace FitnessPlatform.Contracts.Exercises;

public static class WearableExercise
{
    private static readonly (string Activity, string[] NameFragments)[] Rules =
    [
        ("Walking", ["walking", "treadmill walk"]),
        ("Running", ["running", "treadmill run", "jogging"]),
        ("Cycling", ["cycling", "stationary bike", "exercise bike"]),
        ("Elliptical", ["elliptical", "cross trainer"]),
        ("Rowing", ["rowing"]),
        ("Swimming", ["swimming"])
    ];

    public static string[] NameFragments() => Rules.SelectMany(rule => rule.NameFragments).ToArray();

    public static string? Activity(string name, string? exerciseType = null, string? trackingMode = null)
    {
        if (trackingMode is "Strength" or "Bodyweight" or "Hold" ||
            (exerciseType is not null && trackingMode != "Cardio" &&
                !exerciseType.Equals("Cardio", StringComparison.OrdinalIgnoreCase)))
            return null;

        foreach (var (activity, fragments) in Rules)
            if (fragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
                return activity;
        return null;
    }
}
