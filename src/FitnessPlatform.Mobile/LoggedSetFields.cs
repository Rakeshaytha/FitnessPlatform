using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class LoggedSetFields : VerticalStackLayout
{
    private readonly Entry reps = new() { Keyboard = Keyboard.Numeric, Placeholder = "Reps" };
    private readonly Entry weight = new() { Keyboard = Keyboard.Numeric, Placeholder = "Weight (kg)" };
    private readonly Entry seconds = new() { Keyboard = Keyboard.Numeric, Placeholder = "Duration (sec)" };

    private readonly MemberAppSettings settings;
    private readonly SetTiming? timing;
    private readonly SetTimingControls? timingControls;

    public void SetTimingActive(bool active)
    {
        if (timingControls is not null)
            timingControls.IsVisible = active;
    }

    public void StopTiming() => timing?.Stop();

    public LoggedSetFields(int? savedReps = null, decimal? savedWeight = null, int? savedDuration = null, MemberAppSettings? settings = null, bool durationFirst = false, bool showTimers = false, Func<bool>? isResting = null, ExerciseElapsedClock? exerciseClock = null)
    {
        reps.Text = savedReps?.ToString();
        this.settings = settings ?? new();
        weight.Placeholder = $"Weight ({this.settings.WeightUnit})";
        weight.Text = savedWeight is decimal kg ? this.settings.DisplayWeight(kg).ToString() : null;
        seconds.Text = savedDuration?.ToString();
        Spacing = 8;
        var primary = new Grid { ColumnSpacing = 12 };
        primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        primary.Add(Field(durationFirst ? seconds : reps), 0);
        primary.Add(Field(weight), 1);
        Add(primary);

        var extra = Field(durationFirst ? reps : seconds);
        extra.IsVisible = !string.IsNullOrWhiteSpace((durationFirst ? reps : seconds).Text);
        var toggle = new Button();
        WorkoutIcon.Apply(toggle, extra.IsVisible ? "−" : "+", extra.IsVisible ? "Hide extra measurement" : "Show extra measurement");
        toggle.Clicked += (_, _) =>
        {
            extra.IsVisible = !extra.IsVisible;
            WorkoutIcon.Apply(toggle, extra.IsVisible ? "−" : "+", extra.IsVisible ? "Hide extra measurement" : "Show extra measurement");
        };
        Add(toggle);
        Add(extra);
        if (showTimers && (this.settings.ShowsTimer(WorkoutTimerLevels.Set) || this.settings.ShowsTimer(WorkoutTimerLevels.Rep)))
        {
            timing = new SetTiming();
            timingControls = new SetTimingControls(timing, this.settings, isResting, exerciseClock);
            Add(timingControls);
        }
    }

    private static VerticalStackLayout Field(Entry field)
    {
        SemanticProperties.SetDescription(field, field.Placeholder);
        return new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = field.Placeholder, FontSize = 12 }, field }
        };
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

        if (settings.ShowsTimer(WorkoutTimerLevels.Set))
            duration = timing?.ElapsedSeconds ?? duration;
        if (repCount is null)
            repCount = timing?.RecordedReps;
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
