using System.Text.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseProgressSection : VerticalStackLayout
{
    private readonly MemberTrainingApi api;
    private readonly MemberAppSettings settings;
    private readonly Guid exerciseId;
    private readonly VerticalStackLayout details = new() { Spacing = 8, IsVisible = false };
    private readonly AppSelectionField metric = new() { Title = "Progress metric" };
    private readonly VerticalStackLayout chart = new() { Spacing = 8 };
    private List<WorkoutExerciseTrendPoint>? points;
    private bool loading;
    private readonly bool kinetic;

    public ExerciseProgressSection(MemberTrainingApi api, Guid exerciseId, MemberAppSettings settings, bool kinetic = false)
    {
        this.api = api;
        this.kinetic = kinetic;
        this.exerciseId = exerciseId;
        this.settings = settings;
        metric.ItemsSource = new[] { "Reps", $"Weight ({settings.WeightUnit})", "Duration" };
        metric.SelectedIndex = 0;
        Spacing = 8;
        Add(WorkoutIcon.Header(ExerciseSection.Band("Exercise progress", "↗", progress: true),
            WorkoutIcon.Create("↗", "Show or hide exercise progress", ToggleAsync)));
        Add(details);
        metric.SelectedIndexChanged += (_, _) => DrawChart();
    }

    private async Task ToggleAsync()
    {
        details.IsVisible = !details.IsVisible;
        if (!details.IsVisible || points is not null || loading)
            return;

        loading = true;
        details.Children.Clear();
        details.Add(MemberContentPage.Text("Loading exercise progress…"));
        if (kinetic) KineticLogPage.StyleLog(details);
        try
        {
            points = await api.GetAsync<List<WorkoutExerciseTrendPoint>>(
                $"{MemberTrainingApi.SessionsPath}/exercises/{exerciseId}/trend");
            details.Children.Clear();
            if (points.Count == 0)
                details.Add(MemberContentPage.Text("Log sets to start tracking your progress."));
            else
            {
                details.Add(MemberContentPage.Text("Best set per day in recent finished workouts"));
                details.Add(metric);
                details.Add(chart);
                DrawChart();
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            details.Children.Clear();
            details.Add(MemberContentPage.Text("Could not load progress. Close this section and reopen it to try again."));
        }
        finally
        {
            loading = false;
            if (kinetic) KineticLogPage.StyleLog(details);
        }
    }

    private void DrawChart()
    {
        chart.Children.Clear();
        if (points is null)
            return;

        var measure = metric.SelectedIndex switch
        {
            1 => WorkoutAnalyticsMetric.PeakWeight,
            2 => WorkoutAnalyticsMetric.ExerciseTime,
            _ => WorkoutAnalyticsMetric.Reps
        };
        var days = points.GroupBy(point => point.Date).OrderBy(day => day.Key)
            .Select(day => new WorkoutAnalyticsPoint(day.Key, new WorkoutAnalyticsTotals(
                0, 0, day.Max(point => point.Reps), null, day.Max(point => point.WeightKg is decimal kg ? settings.DisplayWeight(kg) : (decimal?)null), day.Max(point => point.DurationSeconds))))
            .Where(point => point.Totals.Value(measure).HasValue).ToList();
        if (days.Count == 0)
        {
            chart.Add(MemberContentPage.Text("No values recorded for this metric yet."));
            if (kinetic) KineticLogPage.StyleLog(chart);
            return;
        }

        var latest = days[^1].Totals.Value(measure)!.Value;
        var best = days.Max(day => day.Totals.Value(measure))!.Value;
        string FormatValue(decimal value) => measure switch
        {
            WorkoutAnalyticsMetric.ExerciseTime => settings.FormatTimer((int)value),
            WorkoutAnalyticsMetric.PeakWeight => $"{value:0.##} {settings.WeightUnit}",
            _ => $"{value:0.##} reps"
        };
        chart.Add(ExerciseSection.Band($"Latest {FormatValue(latest)} · Best {FormatValue(best)}", "↗", progress: true));
        var plot = new WorkoutAnalyticsPlot(days, measure, Math.Max(1m, best), selectedColor: kinetic ? KineticLogPage.Cyan : Color.FromArgb("#38BDF8"),
            barColor: kinetic ? Color.FromArgb("#287292") : Color.FromArgb("#287292"),
            axisColor: kinetic ? KineticLogPage.Muted : null, gridColor: kinetic ? KineticLogPage.Line : null, axisLabel: value => measure == WorkoutAnalyticsMetric.ExerciseTime ? settings.FormatTimer((int)value) : value.ToString("0.##"));
        var graph = new GraphicsView { Drawable = plot, HeightRequest = 175, MinimumWidthRequest = plot.MinimumWidth };
        var dates = new AppSelectionField
        {
            Title = "Recorded day",
            ItemsSource = days.Select(day => $"{day.PeriodStart:d MMM yyyy} · {FormatValue(day.Totals.Value(measure)!.Value)}").ToList(),
            SelectedIndex = days.Count - 1
        };
        dates.SelectedIndexChanged += (_, _) =>
        {
            plot.SelectedIndex = dates.SelectedIndex;
            graph.Invalidate();
        };
        chart.Add(new ScrollView { Content = graph, Orientation = ScrollOrientation.Horizontal, HeightRequest = 190 });
        chart.Add(dates);
        if (kinetic) KineticLogPage.StyleLog(chart);
    }
}
