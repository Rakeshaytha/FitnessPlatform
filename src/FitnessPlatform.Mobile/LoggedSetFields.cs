using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class LoggedSetFields : VerticalStackLayout
{
    private readonly Entry reps = new() { Keyboard = Keyboard.Numeric, Placeholder = "Reps" };
    private readonly Entry weight = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry seconds = new() { Keyboard = Keyboard.Numeric };

    private readonly Entry distance = new() { Keyboard = Keyboard.Numeric };
    private readonly ExerciseSetMode mode;
    private readonly MemberAppSettings settings;
    private readonly View? durationDetails;
    private readonly SetTiming? timing;
    private readonly SetTimingControls? timingControls;

    public void SetTimingActive(bool active)
    {
        if (timingControls is not null)
            timingControls.IsVisible = active;
    }

    public void StopTiming() => timing?.Stop();

    public LoggedSetFields(int? savedReps = null, decimal? savedWeight = null, int? savedDuration = null, MemberAppSettings? settings = null, ExerciseSetMode mode = ExerciseSetMode.Bodyweight, bool showTimers = false, WorkoutRestCountdown? rest = null, ExerciseElapsedClock? exerciseClock = null, bool showDistance = false, decimal? savedDistance = null, View? previous = null)
    {
        this.mode = mode;
        reps.Text = savedReps?.ToString();
        this.settings = settings ?? new();
        weight.Placeholder = mode == ExerciseSetMode.Bodyweight ? $"Added weight ({this.settings.WeightUnit}, optional)" : $"Weight ({this.settings.WeightUnit})";
        weight.Text = savedWeight is decimal kg ? this.settings.DisplayWeight(kg).ToString() : null;
        seconds.Text = savedDuration is int duration ? this.settings.FormatDurationInput(duration) : null;
        Spacing = 8;
        var primary = new Grid { ColumnSpacing = 8 };
        distance.Placeholder = $"Distance ({this.settings.DistanceUnit}, optional)";
        distance.Text = savedDistance is decimal metres ? this.settings.DisplayDistance(metres).ToString() : null;
        var ordered = mode.UsesDuration() ? (showDistance ? new[] { seconds, distance } : new[] { seconds }) : new[] { weight, reps };
        seconds.Placeholder = mode.UsesDuration() ? $"Duration ({this.settings.DurationInputUnit})" : $"Duration ({this.settings.DurationInputUnit}, optional)";
        seconds.Keyboard = Keyboard.Text;
        if (previous is not null && !mode.UsesDuration())
        {
            primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            primary.Add(new VerticalStackLayout
            {
                Spacing = 5,
                Children = { new Label { Text = "Previous", FontSize = 12 }, previous }
            }, 0);
        }
        else if (previous is not null)
            Add(previous);
        foreach (var field in ordered)
        {
            var column = primary.ColumnDefinitions.Count;
            primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            primary.Add(Field(field), column);
        }
        Add(primary);
        if (!mode.UsesDuration())
        {
            durationDetails = Field(seconds);
            durationDetails.IsVisible = false;
            Add(durationDetails);
        }
        if (showTimers && (this.settings.ShowsTimer(WorkoutTimerLevels.Set) || this.settings.ShowsTimer(WorkoutTimerLevels.Rep) || this.settings.ShowsTimer(WorkoutTimerLevels.Rest)))
        {
            timing = new SetTiming();
            timingControls = new SetTimingControls(timing, this.settings, rest, exerciseClock,
                mode.UsesDuration() ? value => seconds.Text = this.settings.FormatDurationInput(value) : null);
            Add(timingControls);
        }
    }

    public bool HasEnteredValues => new[] { reps.Text, weight.Text, seconds.Text, distance.Text }.Any(value => !string.IsNullOrWhiteSpace(value));

    public View SetActions(Page page, string label, Func<Task> save, Func<Task>? more = null, bool showLabel = false)
    {
        View done;
        if (showLabel)
        {
            var button = new Button { Text = label, MinimumHeightRequest = 48, IsEnabled = false };
            void RefreshAvailability() => button.IsEnabled = TryRead(out _);

            foreach (var field in new[] { reps, weight, seconds, distance })
                field.TextChanged += (_, _) => RefreshAvailability();

            button.Clicked += async (_, _) =>
            {
                button.IsEnabled = false;
                try { await save(); }
                finally { RefreshAvailability(); }
            };
            RefreshAvailability();
            done = button;
        }
        else
        {
            done = WorkoutIcon.Create("✓", label, save, primary: true);
        }
        var info = WorkoutIcon.Create("ⓘ", "Set details", () =>
        {
            if (durationDetails is null)
                return page.DisplayAlertAsync("Set details", "Enter a duration or choose Use time when the set timer is enabled.", "OK");
            durationDetails.IsVisible = !durationDetails.IsVisible;
            return Task.CompletedTask;
        });
        var actions = new HorizontalStackLayout { Spacing = 8, Children = { done, info } };
        if (more is not null)
            actions.Add(WorkoutIcon.Create("⋯", "More exercise actions", more));

        if (showLabel) return actions;

        foreach (var field in new[] { reps, weight, seconds, distance })
        {
            field.ReturnType = ReturnType.Done;
            field.Completed += async (_, _) =>
            {
                if (!done.IsEnabled || !IsEnabled) return;
                done.IsEnabled = false;
                try { await save(); }
                finally { done.IsEnabled = true; }
            };
        }
        return actions;
    }

    private static VerticalStackLayout Field(Entry field)
    {
        SemanticProperties.SetDescription(field, field.Placeholder);
        var caption = field.Placeholder;
        field.Placeholder = "—";
        field.HorizontalTextAlignment = TextAlignment.Center;
        field.FontFamily = "monospace";
        field.FontAttributes = FontAttributes.Bold;
        field.MinimumHeightRequest = 44;
        return new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = caption, FontSize = 12 },
                new Border
                {
                    Content = field, Padding = new Thickness(4, 0),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 }
                } }
        };
    }

    public bool TryRead(out LoggedExerciseSet set)
    {
        set = new();
        if (!ReadInt(reps.Text, out var repCount) || !ExerciseLoggingDefaults.TryParseDuration(seconds.Text, out var duration)
            || repCount > 10000 || duration > 86400)
            return false;

        decimal? kilograms = null;
        if (!string.IsNullOrWhiteSpace(weight.Text))
        {
            if (!decimal.TryParse(weight.Text, out var value) || value < 0 || value > settings.DisplayWeight(2000))
                return false;
            kilograms = settings.WeightInKg(value);
        }

        decimal? metres = null;
        if (!string.IsNullOrWhiteSpace(distance.Text))
        {
            if (!decimal.TryParse(distance.Text, out var value) || value < 0 || value > settings.DisplayDistance(500000))
                return false;
            metres = settings.DistanceInMetres(value);
        }

        if (mode.ValidateSet(repCount, kilograms, duration) is not null)
            return false;

        if (!mode.UsesDuration() && settings.ShowsTimer(WorkoutTimerLevels.Set))
            duration ??= timing?.ElapsedSeconds;
        set = new LoggedExerciseSet(repCount, kilograms, duration, metres);
        return true;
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
