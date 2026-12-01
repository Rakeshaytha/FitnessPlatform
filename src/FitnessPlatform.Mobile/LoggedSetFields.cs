using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class LoggedSetFields : VerticalStackLayout
{
    private readonly Entry reps = new() { Keyboard = Keyboard.Numeric, Placeholder = "Reps" };
    private readonly Entry weight = new() { Keyboard = Keyboard.Numeric, Placeholder = "Weight (kg)" };
    private readonly Entry seconds = new() { Keyboard = Keyboard.Numeric, Placeholder = "Duration (sec)" };

    private readonly MemberAppSettings settings;

    public LoggedSetFields(int? savedReps = null, decimal? savedWeight = null, int? savedDuration = null, MemberAppSettings? settings = null)
    {
        reps.Text = savedReps?.ToString();
        this.settings = settings ?? new();
        weight.Placeholder = $"Weight ({this.settings.WeightUnit})";
        weight.Text = savedWeight is decimal kg ? this.settings.DisplayWeight(kg).ToString() : null;
        seconds.Text = savedDuration?.ToString();
        Spacing = 4;
        foreach (var field in new[] { reps, weight, seconds })
        {
            SemanticProperties.SetDescription(field, field.Placeholder);
            Add(new Label { Text = field.Placeholder, FontSize = 12 });
            Add(field);
        }
    }

    public bool TryRead(out LoggedExerciseSet set, bool hasRecordedDistance = false)
    {
        set = new();
        if (!ReadInt(reps.Text, out var repCount) || !ReadInt(seconds.Text, out var duration)
            || repCount > 10000 || duration > 86400)
            return false;

        decimal? kilograms = null;
        if (!string.IsNullOrWhiteSpace(weight.Text))
        {
            if (!decimal.TryParse(weight.Text, out var value) || value < 0 || value > settings.DisplayWeight(2000))
                return false;
            kilograms = settings.WeightInKg(value);
        }

        set = new LoggedExerciseSet(repCount, kilograms, duration);
        return repCount > 0 || duration > 0 || hasRecordedDistance;
    }

    private static bool ReadInt(string? text, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!int.TryParse(text, out var parsed) || parsed < 0)
            return false;
        value = parsed;
        return true;
    }
}
