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
    private readonly SegmentedPills metrics;
    private int selectedMetric;
    private readonly VerticalStackLayout chart = new() { Spacing = 8 };
    private List<WorkoutExerciseTrendPoint>? points;
    private bool loading;
    private readonly bool kinetic;
    private readonly ExerciseAnalyticsScope scope;
    private readonly bool compact;

    public ExerciseProgressSection(MemberTrainingApi api, Guid exerciseId, MemberAppSettings settings, bool kinetic = false, bool showToggle = true,
        ExerciseAnalyticsScope? scope = null, bool compact = false)
    {
        this.api = api;
        this.kinetic = kinetic;
        this.exerciseId = exerciseId;
        this.settings = settings;
        this.scope = scope ?? new();
        this.compact = compact;
        selectedMetric = this.scope.InitialMetric;
        metrics = new SegmentedPills(["Reps", "Weight", "Duration"], SelectMetricAsync);
        metrics.Select(selectedMetric);
        Spacing = 8;
        if (showToggle && kinetic)
        {
            Resources.Add(WorkoutActionStyles.Sheet);
            var expand = WorkoutActionStyles.Progress(ToggleAsync);
            details.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName == nameof(IsVisible))
                {
                    expand.Text = details.IsVisible ? "Exercise progress  ▴" : "Exercise progress  ▾";
                    SemanticProperties.SetDescription(expand, details.IsVisible ? "Hide exercise progress" : "Show exercise progress");
                }
            };
            SemanticProperties.SetDescription(expand, "Show exercise progress");
            Add(expand);
        }
        else if (showToggle)
        {
            Add(WorkoutIcon.Header(ExerciseSection.Band("Exercise progress", "↗", progress: true),
                WorkoutIcon.Create("↗", "Show or hide exercise progress", ToggleAsync)));
        }
        if (compact)
        {
            Add(new Label { Text = "Exercise progress", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = KineticLogPage.Ink });

            Loaded += async (_, _) => await ShowAsync();
        }
        Add(details);
    }

    private async Task ToggleAsync()
    {
        details.IsVisible = !details.IsVisible;
        if (details.IsVisible) await ShowAsync();
    }

    public async Task ShowAsync()
    {
        details.IsVisible = true;
        if (points is not null || loading)
            return;

        loading = true;
        details.Children.Clear();
        details.Add(MemberContentPage.Text("Loading exercise progress…"));
        if (kinetic) KineticLogPage.StyleLog(details);
        try
        {
            points = scope.IncludeCompleted
                ? await api.GetAsync<List<WorkoutExerciseTrendPoint>>(scope.TrendPath(exerciseId))
                : [];
            details.Children.Clear();
            if (compact)
                DrawPreview(points);
            else if (points.Count == 0)
                details.Add(MemberContentPage.Text("No completed sets match this selection."));
            else
            {
                details.Add(MemberContentPage.Text($"Best set per {scope.Interval.ToString().ToLowerInvariant()} · recent 50 sets"));
                details.Add(metrics);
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
            metrics.Select(selectedMetric);
        }
    }

    private void DrawPreview(List<WorkoutExerciseTrendPoint> matches)
    {
        var periods = matches.GroupBy(point => scope.PeriodStart(point.Date)).OrderBy(group => group.Key).ToArray();
        decimal[] Series(Func<WorkoutExerciseTrendPoint, decimal?> selector) => periods
            .Select(period => period.Max(selector)).Where(value => value > 0).Select(value => value!.Value).ToArray();

        var candidates = new (string Label, decimal[] Values)[]
        {
            ("Peak weight", Series(point => point.WeightKg)),
            ("Best set reps", Series(point => point.Reps)),
            ("Best set duration", Series(point => point.DurationSeconds))
        };
        var series = candidates.FirstOrDefault(item => item.Values.Length >= 2);
        if (series.Values is null)
        {
            details.Add(MemberContentPage.Text(matches.Count == 0 ? "No matching completed sets" : "More sessions needed"));
            return;
        }
        var change = (series.Values[^1] - series.Values[0]) / series.Values[0] * 100m;
        details.Add(new Label { Text = $"{series.Label} · {change:+0.#;-0.#;0}%", FontSize = 13,
            TextColor = change >= 0 ? Color.FromArgb("#67D5AA") : KineticLogPage.Muted });
        details.Add(new GraphicsView { HeightRequest = 48, Drawable = new SavedExerciseSummary.Sparkline(series.Values), InputTransparent = true });
    }

    private Task SelectMetricAsync(int index)
    {
        selectedMetric = index;
        metrics.Select(index);
        DrawChart();
        return Task.CompletedTask;
    }

    private void DrawChart()
    {
        chart.Children.Clear();
        if (points is null)
            return;

        var measure = selectedMetric switch
        {
            1 => WorkoutAnalyticsMetric.PeakWeight,
            2 => WorkoutAnalyticsMetric.ExerciseTime,
            _ => WorkoutAnalyticsMetric.Reps
        };
        var days = points.GroupBy(point => scope.PeriodStart(point.Date)).OrderBy(day => day.Key)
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
        var graph = new GraphicsView { Drawable = plot, HeightRequest = 175, WidthRequest = plot.MinimumWidth };
        var dates = new AppSelectionField
        {
            Title = "Recorded period",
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
