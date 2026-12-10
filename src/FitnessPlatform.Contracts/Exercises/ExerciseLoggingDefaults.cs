using System.Globalization;
using System.Text.RegularExpressions;

namespace FitnessPlatform.Contracts.Exercises;

public enum ExerciseSetMode { Strength, Bodyweight, Hold, Cardio }

public static partial class ExerciseLoggingDefaults
{
    public static IReadOnlyDictionary<string, string> TrackingModes { get; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>
        {
            ["Strength"] = "Reps and weight",
            ["Bodyweight"] = "Reps first",
            ["Cardio"] = "Cardio duration first",
            ["Hold"] = "Hold duration first"
        });

    public static ExerciseSetMode ResolveMode(string name, string? type, string? equipment,
        string? trackingMode, int? plannedDuration = null) => trackingMode switch
    {
        "Strength" => ExerciseSetMode.Strength,
        "Bodyweight" => ExerciseSetMode.Bodyweight,
        "Hold" => ExerciseSetMode.Hold,
        "Cardio" => ExerciseSetMode.Cardio,
        _ when IsCardio(name, type, null) => ExerciseSetMode.Cardio,
        _ when PrefersDuration(name, type, plannedDuration) => ExerciseSetMode.Hold,
        _ when string.IsNullOrWhiteSpace(equipment) || equipment.Equals("Bodyweight", StringComparison.OrdinalIgnoreCase)
            || name.Contains("push-up", StringComparison.OrdinalIgnoreCase) => ExerciseSetMode.Bodyweight,
        _ => ExerciseSetMode.Strength
    };

    public static bool UsesDuration(this ExerciseSetMode mode) => mode is ExerciseSetMode.Cardio or ExerciseSetMode.Hold;

    public static bool ShowsDistance(this ExerciseSetMode mode, string? equipment) =>
        mode == ExerciseSetMode.Cardio && !string.Equals(equipment, "Bodyweight", StringComparison.OrdinalIgnoreCase);

    public static string? ValidateSet(this ExerciseSetMode mode, int? reps, decimal? weight, int? duration) => mode switch
    {
        _ when reps is < 0 or > 10000 || weight is < 0 or > 2000 || duration is < 0 or > 86400 => "Check the set measurements and try again.",
        ExerciseSetMode.Strength when reps is not > 0 || weight is not > 0 => "Enter positive reps and weight.",
        ExerciseSetMode.Bodyweight when reps is not > 0 => "Enter positive reps.",
        _ when mode.UsesDuration() && duration is not > 0 => "Enter a duration or choose Use time.",
        _ => null
    };

    public static bool PrefersDuration(string name, string? exerciseType, int? plannedDuration = null,
        string? trackingMode = null) => trackingMode switch
    {
        "Cardio" or "Hold" => true,
        "Strength" or "Bodyweight" => false,
        _ => plannedDuration > 0 ||
             exerciseType?.Equals("Cardio", StringComparison.OrdinalIgnoreCase) == true ||
             TimedExercise().IsMatch(name)
    };

    [GeneratedRegex(@"\b(treadmill|cycling|stationary bike|exercise bike|elliptical|cross trainer|plank|isometric hold)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimedExercise();

    public static bool IsCardio(string name, string? exerciseType, string? trackingMode) =>
        trackingMode is not null ? trackingMode == "Cardio"
        : exerciseType?.Equals("Cardio", StringComparison.OrdinalIgnoreCase) == true || CardioMachine().IsMatch(name);

    [GeneratedRegex(@"\b(treadmill|cycling|stationary bike|exercise bike|elliptical|cross trainer)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CardioMachine();

    public static bool TryParseDuration(string? input, out int? seconds)
    {
        seconds = null;
        if (string.IsNullOrWhiteSpace(input)) return true;
        var parts = input.Trim().Split(':');
        if (parts.Length > 3) return false;

        long elapsed = 0;
        for (var index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out var part) ||
                (index > 0 && (parts[index].Length != 2 || part >= 60)))
                return false;
            elapsed = elapsed * 60 + part;
            if (elapsed > 86400) return false;
        }
        seconds = (int)elapsed;
        return true;
    }

    public static string FormatDuration(int seconds) => seconds < 60
        ? $"{seconds} s"
        : seconds < 3600 ? $"{seconds / 60}:{seconds % 60:00}"
        : $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
}
