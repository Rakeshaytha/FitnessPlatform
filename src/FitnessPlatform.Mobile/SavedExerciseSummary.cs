using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;
using Microsoft.Maui.Controls.Shapes;

namespace FitnessPlatform.Mobile;

internal static class SavedExerciseSummary
{
    private static readonly Color Accent = Color.FromArgb("#67D5AA");
    private static readonly Color Panel = Color.FromArgb("#1B2530");
    private static readonly Color Muted = KineticLogPage.Muted;
    private static readonly Color Ink = KineticLogPage.Ink;

    internal static View Sets(WorkoutSessionSetResponse[] sets, MemberAppSettings settings)
    {
        var rows = new VerticalStackLayout { Spacing = 8 };
        rows.Add(Label($"Completed sets ({sets.Length})", 17, bold: true));
        foreach (var set in sets)
        {
            var metrics = string.Join("  ·  ", new[]
            {
                set.ActualWeightKg is decimal weight ? settings.FormatWeight(weight) : null,
                set.ActualReps is int reps ? $"{reps} reps" : null,
                set.ActualDurationSeconds is int seconds ? settings.FormatTimer(seconds) : null,
                set.ActualDistanceMeters is decimal meters ? settings.FormatDistance(meters) : null
            }.OfType<string>());
            var row = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
            row.Add(Label($"SET {set.SetNumber}", 11, Muted, bold: true), 0);
            row.Add(Label(metrics, 14, bold: true), 1);
            row.Add(Label("Done", 12, Accent, bold: true), 2);
            rows.Add(Card(row));
        }

        return new ContentView { Content = rows };
    }

    internal static View Insights(WorkoutSessionExerciseResponse exercise, WorkoutSessionSetResponse[] sets,
        MemberAppSettings settings, MemberTrainingApi api, ExerciseAnalyticsScope? scope = null, bool showTrend = true)
    {
        var body = new VerticalStackLayout { Spacing = 10, Margin = new Thickness(0, 8, 0, 0) };
        body.Add(Label("Exercise summary insights", 19, bold: true));
        var metrics = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        void AddMetric(string title, string value)
        {
            var tile = Card(new VerticalStackLayout { Spacing = 4, Children = { Label(title, 12, Muted), Label(value, 16, bold: true) } });
            tile.Margin = new Thickness(0, 0, 6, 6);
            tile.MinimumWidthRequest = 95;
            FlexLayout.SetGrow(tile, 1);
            metrics.Add(tile);
        }

        var lifts = sets.Where(set => set.ActualWeightKg > 0 && set.ActualReps > 0).ToArray();
        if (lifts.Length > 0)
        {
            var volume = lifts.Sum(set => set.VolumeKg ?? set.ActualWeightKg!.Value * set.ActualReps!.Value);
            AddMetric("Total volume", settings.FormatWeight(volume));
            // Use the Epley estimate for sets of up to ten reps and the actual load for singles.
            var estimates = lifts.Where(set => set.ActualReps <= 10)
                .Select(set => set.ActualWeightKg!.Value * (set.ActualReps == 1 ? 1 : 1 + set.ActualReps!.Value / 30m)).ToArray();
            if (estimates.Length > 0) AddMetric("Estimated 1RM", settings.FormatWeight(estimates.Max()));
        }

        var seconds = sets.Sum(set => set.ActualDurationSeconds ?? 0);
        if (seconds > 0) AddMetric("Recorded time", settings.FormatTimer(seconds));
        var distance = sets.Sum(set => set.ActualDistanceMeters ?? 0);
        if (distance > 0) AddMetric("Distance", settings.FormatDistance(distance));

        var timedReps = sets.Where(set => set.ActualReps > 0 && set.ActualDurationSeconds > 0).ToArray();
        if (timedReps.Length > 0)
        {
            var secondsPerRep = timedReps.Sum(set => (decimal)set.ActualDurationSeconds!.Value) / timedReps.Sum(set => (decimal)set.ActualReps!.Value);
            AddMetric("Avg. rep pace", $"{secondsPerRep:0.0} s/rep");
        }
        if (metrics.Children.Count > 0) body.Add(metrics);

        var details = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) } };

        if (!string.IsNullOrWhiteSpace(exercise.MuscleGroup))
        {
            var primary = ExerciseMuscleMap.Tags(exercise.MuscleGroup);
            var front = ExerciseMuscleMap.Front;
            var regions = front.Any(region => ExerciseMuscleMap.ColorFor(region.Group, primary, []) != ExerciseMuscleMap.NeutralColor)
                ? front : ExerciseMuscleMap.Back;
            var diagram = new GraphicsView
            {
                HeightRequest = 65, InputTransparent = true,
                Drawable = new ExerciseFormGuide.MuscleDrawing(regions, primary, [])
            };
            AutomationProperties.SetIsInAccessibleTree(diagram, false);
            details.Add(Card(new VerticalStackLayout { Spacing = 5, Children =
                { Label("Target muscles", 14, bold: true), diagram, Label(exercise.MuscleGroup, 12, Muted) } }), 0);

        }
        if (showTrend)
            details.Add(Card(new ExerciseProgressSection(api, exercise.ExerciseId, settings, showToggle: false,
                scope: scope, compact: true)), details.Children.Count == 0 ? 0 : 1);
        if (details.Children.Count == 1) Grid.SetColumnSpan((View)details.Children[0], 2);
        if (details.Children.Count > 0) body.Add(details);


        var notes = new[] { exercise.ExerciseInstructions, exercise.PlannedNotes, exercise.Notes }
            .Where(note => !string.IsNullOrWhiteSpace(note)).Distinct().ToArray();
        var setNotes = sets.Where(set => !string.IsNullOrWhiteSpace(set.Notes)).ToArray();
        if (notes.Length > 0 || setNotes.Length > 0)
        {
            body.Add(Label("Form & notes", 16, bold: true));
            foreach (var note in notes) body.Add(Label(note!, 14, Muted));
            foreach (var set in setNotes) body.Add(Label($"Set {set.SetNumber} · {set.Notes}", 14, Muted));
        }
        return new ContentView { Content = body };
    }

    private static Border Card(View content) => new()
    {
        Content = content, BackgroundColor = Panel, Stroke = KineticLogPage.Line,
        StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(10),
        MinimumHeightRequest = 44
    };

    private static Label Label(string text, double size, Color? color = null, bool bold = false) => new()
    {
        Text = text, FontSize = size, TextColor = color ?? Ink, VerticalOptions = LayoutOptions.Center,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
    };

    internal sealed class Sparkline(decimal[] values) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            if (bounds.Width < 8 || bounds.Height < 8) return;
            var min = values.Min();
            var span = values.Max() - min;
            var line = new PathF();
            for (var index = 0; index < values.Length; index++)
            {
                var x = 4 + (bounds.Width - 8) * index / (values.Length - 1);
                var y = span == 0 ? bounds.Height / 2 : bounds.Height - 4 - (bounds.Height - 8) * (float)((values[index] - min) / span);
                if (index == 0) line.MoveTo(x, y);
                else line.LineTo(x, y);
                if (index == values.Length - 1)
                {
                    canvas.FillColor = Accent;
                    canvas.FillCircle(x, y, 3);
                }
            }
            canvas.StrokeSize = 2;
            canvas.StrokeColor = Accent;
            canvas.DrawPath(line);
        }
    }
}
