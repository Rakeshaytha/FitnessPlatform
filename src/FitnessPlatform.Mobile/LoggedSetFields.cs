using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class LoggedSetFields : VerticalStackLayout
{
    private readonly Entry reps = new() { Keyboard = Keyboard.Numeric, Placeholder = "Reps" };
    private readonly Entry weight = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry seconds = new() { Keyboard = Keyboard.Numeric };

    private readonly Entry rpe = new() { Keyboard = Keyboard.Numeric, Placeholder = "RPE (1–10)" };
    private readonly Entry notes = new() { Placeholder = "Set notes", MaxLength = 1000 };
    private string? previousReps, previousWeight;
    private bool acceptedDefaults;
    private event Action? DefaultsChanged;
    private readonly Entry distance = new() { Keyboard = Keyboard.Numeric };
    private readonly ExerciseSetMode mode;
    private readonly MemberAppSettings settings;
    private readonly SetTiming? timing;
    private readonly SetTimingControls? timingControls;

    public void SetTimingActive(bool active)
    {
        if (timingControls is not null)
            timingControls.IsVisible = active;
    }

    public void StopTiming() => timing?.Stop();

    public LoggedSetFields(int? savedReps = null, decimal? savedWeight = null, int? savedDuration = null, MemberAppSettings? settings = null, ExerciseSetMode mode = ExerciseSetMode.Bodyweight, bool showTimers = false, WorkoutRestCountdown? rest = null, ExerciseElapsedClock? exerciseClock = null, bool showDistance = false, decimal? savedDistance = null, View? previous = null, Draft? draft = null, decimal? savedRpe = null, string? savedNotes = null, View? secondaryAction = null)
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
        if (previous is not null) Add(previous);
        rpe.Text = savedRpe?.ToString();
        notes.Text = savedNotes;
        if (!mode.UsesDuration())
        {
            primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            primary.Add(StepField(weight, 2.5m), 0);
            primary.Add(StepField(reps, 1), 1);
            Add(primary);
            if (previous is PreviousExerciseSet reference) UsePrevious(reference);
        }
        else
        {
            foreach (var field in ordered)
            {
                var column = primary.ColumnDefinitions.Count;
                primary.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                primary.Add(Field(field), column);
            }
            Add(primary);
        }
        var extraFields = new VerticalStackLayout { Spacing = 5, IsVisible = savedRpe.HasValue || !string.IsNullOrWhiteSpace(savedNotes) };
        if (!mode.UsesDuration()) extraFields.Add(Field(seconds));
        extraFields.Add(FilledControl.Columns(Field(rpe), Field(notes, numeric: false)));
        var details = AppControls.Action("+  RPE / Notes", () =>
        {
            extraFields.IsVisible = !extraFields.IsVisible;
            return Task.CompletedTask;
        }, primary: false);
        details.FontSize = 12;
        details.MinimumHeightRequest = 44;
        details.HorizontalOptions = LayoutOptions.Start;
        void ShowDetailsState()
        {
            details.Text = extraFields.IsVisible ? "−  RPE / Notes" : "+  RPE / Notes";
            SemanticProperties.SetDescription(details,
                extraFields.IsVisible ? "Hide optional set details" : "Show optional set details");
        }
        extraFields.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(IsVisible)) ShowDetailsState();
        };
        ShowDetailsState();
        Add(secondaryAction is null ? details : WorkoutIcon.Header(details, secondaryAction));
        Add(extraFields);
        if (draft is not null)
        {
            reps.Text = draft.Reps;
            weight.Text = draft.Weight;
            seconds.Text = draft.Duration;
            distance.Text = draft.Distance;
            rpe.Text = draft.Rpe;
            notes.Text = draft.Notes;
        }
        if (showTimers && (this.settings.ShowsTimer(WorkoutTimerLevels.Set) || this.settings.ShowsTimer(WorkoutTimerLevels.Rep) || this.settings.ShowsTimer(WorkoutTimerLevels.Rest) || exerciseClock is not null))
        {
            timing = draft?.Timing ?? new SetTiming();
            timingControls = new SetTimingControls(timing, this.settings, rest, exerciseClock,
                mode.UsesDuration() ? value => seconds.Text = this.settings.FormatDurationInput(value) : null);
            Insert(previous is null ? 0 : 1, timingControls);
        }
    }

    internal sealed record Draft(string? Reps, string? Weight, string? Duration, string? Distance, string? Rpe, string? Notes, SetTiming? Timing);

    internal Draft CaptureDraft()
    {
        timing?.Stop();
        return new Draft(reps.Text, weight.Text, seconds.Text, distance.Text, rpe.Text, notes.Text, timing);
    }

    public bool HasEnteredValues => new[] { reps.Text, weight.Text, seconds.Text, distance.Text, rpe.Text, notes.Text }.Any(value => !string.IsNullOrWhiteSpace(value));

    public View SetActions(string label, Func<Task> save, Func<Task>? more = null, bool showLabel = false)
    {
        View done;
        if (showLabel)
        {
            var button = new Button { IsEnabled = false };
            AppControls.StyleButton(button, label);
            VisualStateManager.SetVisualStateGroups(button, new VisualStateGroupList
            {
                new VisualStateGroup
                {
                    Name = "CommonStates",
                    States =
                    {
                        new VisualState { Name = "Normal" },
                        new VisualState
                        {
                            Name = "Disabled",
                            Setters =
                            {
                                new Setter { Property = Button.BackgroundColorProperty, Value = KineticLogPage.Raised },
                                new Setter { Property = Button.TextColorProperty, Value = Color.FromArgb("#6B7280") }
                            }
                        }
                    }
                }
            });
            void RefreshAvailability()
            {
                button.IsEnabled = TryRead(out var values);
                if (label.StartsWith("Log set", StringComparison.Ordinal) && values.Reps is int count)
                {
                    var caption = $"Log {count} {(count == 1 ? "rep" : "reps")}";
                    button.Text = values.WeightKg is decimal kg ? $"{caption} · {settings.FormatWeight(kg)}" : caption;
                }
                else
                    button.Text = label;
            }

            foreach (var field in new[] { reps, weight, seconds, distance, rpe, notes })
                field.TextChanged += (_, _) =>
                {
                    var wasReady = button.IsEnabled;
                    RefreshAvailability();
                    if (!wasReady && button.IsEnabled && IsLoaded) WorkoutRestCountdown.ConfirmSet();
                };
            DefaultsChanged += RefreshAvailability;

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
            done = AppControls.Action(label, save);
        }
        var actions = new VerticalStackLayout { Spacing = 5 };
        if (more is not null)
        {
            var options = WorkoutIcon.Create("⋯", "More exercise actions", more);
            options.HorizontalOptions = LayoutOptions.Start;
            actions.Add(options);
        }
        actions.Add(done);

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

    private static View StepField(Entry field, decimal step)
    {
        var name = field.Placeholder;
        var lower = new Button();
        AppControls.StyleButton(lower, "−", primary: false);
        var higher = new Button();
        AppControls.StyleButton(higher, "+", primary: false);
        foreach (var button in new[] { lower, higher })
        {
            button.WidthRequest = 40;
            button.CornerRadius = 0;
            button.BorderWidth = 0;
            button.MinimumHeightRequest = 44;
            button.Padding = 0;
        }
        void Adjust(decimal change)
        {
            decimal.TryParse(Effective(field.Text, field.Placeholder), out var current);
            field.Text = Math.Max(step == 1 ? 1 : 0, current + change).ToString();
        }
        lower.Clicked += (_, _) => Adjust(-step);
        higher.Clicked += (_, _) => Adjust(step);
        SemanticProperties.SetDescription(lower, $"Decrease {name}");
        SemanticProperties.SetDescription(higher, $"Increase {name}");
        var input = Field(field);
        var surface = (View)input.Children[1];
        input.Remove(surface);
        var stepper = new Grid { ColumnSpacing = 1, BackgroundColor = KineticLogPage.Line, ColumnDefinitions =
            { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        stepper.Add(lower, 0);
        stepper.Add(surface, 1);
        stepper.Add(higher, 2);
        if (surface is Border center)
        {
            center.StrokeThickness = 0;
            center.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle();
        }
        input.Add(new Border
        {
            Content = stepper,
            Stroke = KineticLogPage.Line,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 }
        });
        return input;
    }

    private static VerticalStackLayout Field(Entry field, bool numeric = true)
    {
        SemanticProperties.SetDescription(field, field.Placeholder);
        var caption = field.Placeholder;
        field.Placeholder = "—";
        field.HorizontalTextAlignment = numeric ? TextAlignment.Center : TextAlignment.Start;
        if (numeric) field.FontFamily = "monospace";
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

    internal void UsePrevious(PreviousExerciseSet reference)
    {
        if (mode.UsesDuration()) return;
        if (reference.Latest is { } latest) ApplyPrevious(latest);
        else reference.PreviousLoaded += ApplyPrevious;
    }

    internal void AcceptDefaults()
    {
        acceptedDefaults = true;
        reps.Text = Effective(reps.Text, previousReps);
        weight.Text = Effective(weight.Text, previousWeight);
        previousReps = previousWeight = null;
        reps.Placeholder = weight.Placeholder = "—";
    }

    private void ApplyPrevious(WorkoutExerciseTrendPoint previous)
    {
        if (acceptedDefaults) return;
        if (previous.Reps is > 0) reps.Placeholder = previousReps = previous.Reps.Value.ToString();
        if (previous.WeightKg is decimal kg) weight.Placeholder = previousWeight = settings.DisplayWeight(kg).ToString();
        DefaultsChanged?.Invoke();
    }

    private static string? Effective(string? input, string? fallback) =>
        string.IsNullOrWhiteSpace(input) ? fallback : input;

    public bool TryRead(out LoggedExerciseSet set)
    {
        set = new();
        if (!ReadInt(Effective(reps.Text, previousReps), out var repCount) || !ExerciseLoggingDefaults.TryParseDuration(seconds.Text, out var duration)
            || repCount > 10000 || duration > 86400)
            return false;

        decimal? kilograms = null;
        var weightValue = Effective(weight.Text, previousWeight);
        if (!string.IsNullOrWhiteSpace(weightValue))
        {
            if (!decimal.TryParse(weightValue, out var value) || value < 0 || value > settings.DisplayWeight(2000))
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
        decimal? effort = null;
        if (!string.IsNullOrWhiteSpace(rpe.Text))
        {
            if (!decimal.TryParse(rpe.Text, out var value) || value is < 1 or > 10) return false;
            effort = value;
        }
        set = new LoggedExerciseSet(repCount, kilograms, duration, metres)
        {
            Rpe = effort,
            Notes = string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim()
        };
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
