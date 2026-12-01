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
    private readonly Picker metric = new() { Title = "Progress metric" };
    private readonly VerticalStackLayout chart = new() { Spacing = 8 };
    private List<WorkoutExerciseTrendPoint>? points;
    private bool loading;

    public ExerciseProgressSection(MemberTrainingApi api, Guid exerciseId, MemberAppSettings settings)
    {
        this.api = api;
        this.exerciseId = exerciseId;
        this.settings = settings;
        metric.ItemsSource = new[] { "Reps", $"Weight ({settings.WeightUnit})", "Duration (sec)" };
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
        finally { loading = false; }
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
            return;
        }

        var latest = days[^1].Totals.Value(measure)!.Value;
        var best = days.Max(day => day.Totals.Value(measure))!.Value;
        chart.Add(ExerciseSection.Band($"Latest {latest:0.##} · Best {best:0.##}", "↗", progress: true));
        var plot = new WorkoutAnalyticsPlot(days, measure, Math.Max(1m, best), selectedColor: Color.FromArgb("#176052"),
            barColor: Color.FromArgb("#5AA798"));
        var graph = new GraphicsView { Drawable = plot, HeightRequest = 175, MinimumWidthRequest = plot.MinimumWidth };
        var dates = new Picker
        {
            Title = "Recorded day",
            ItemsSource = days.Select(day => $"{day.PeriodStart:d MMM yyyy} · {day.Totals.Value(measure):0.##}").ToList(),
            SelectedIndex = days.Count - 1
        };
        dates.SelectedIndexChanged += (_, _) =>
        {
            plot.SelectedIndex = dates.SelectedIndex;
            graph.Invalidate();
        };
        chart.Add(new ScrollView { Content = graph, Orientation = ScrollOrientation.Horizontal, HeightRequest = 190 });
        chart.Add(dates);
    }
}
