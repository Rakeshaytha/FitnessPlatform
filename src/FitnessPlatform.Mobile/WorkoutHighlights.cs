using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class PreviousExerciseSet : Label
{
    internal WorkoutExerciseTrendPoint? Latest { get; private set; }
    internal event Action<WorkoutExerciseTrendPoint>? PreviousLoaded;

    public PreviousExerciseSet(MemberTrainingApi api, Guid exerciseId, MemberAppSettings settings, bool compact = false)
    {
        async void Load(object? sender, EventArgs args)
        {
            Loaded -= Load;
            try
            {
                var sets = await api.GetAsync<List<WorkoutExerciseTrendPoint>>(
                    $"{MemberTrainingApi.SessionsPath}/exercises/{exerciseId}/trend");
                Latest = sets.FirstOrDefault();
                if (Latest is { } value) PreviousLoaded?.Invoke(value);
                Text = Latest is { } previous
                    ? compact ? $"Last · {settings.DescribeSet(previous)}" : $"Last workout · {settings.DescribeSet(previous)} · {previous.Date:d MMM yyyy}"
                    : "First session";
            }
            catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                Text = "Previous set unavailable.";
            }
        }
        FontSize = 13;
        StyleId = "PreviousExerciseSet";
        TextColor = KineticLogPage.Cyan;
        Loaded += Load;
    }
}

internal sealed class WorkoutHighlight : VerticalStackLayout
{
    public WorkoutHighlight(MemberTrainingApi api, Guid sessionId, Func<Task> openAnalytics, MemberAppSettings settings)
    {
        Spacing = 8;
        var details = new VerticalStackLayout { Spacing = 8 };
        Add(MemberContentPage.Heading("Workout summary", 20));
        Add(details);
        Add(WorkoutIcon.Header(new Label { Text = "Workout analytics" },
            WorkoutIcon.Create("↗", "View workout analytics", openAnalytics)));

        async void Load(object? sender, EventArgs args)
        {
            Loaded -= Load;
            try
            {
                var summary = await api.GetAsync<WorkoutSessionSummaryResponse>(
                    $"{MemberTrainingApi.SessionsPath}/{sessionId}/summary");
                var stats = new Grid { ColumnSpacing = 8 };
                stats.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                stats.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                stats.Add(MemberContentPage.Card(MemberContentPage.Heading(summary.CompletedExercises.ToString(), 22),
                    MemberContentPage.Text("Exercises completed")), 0);
                stats.Add(MemberContentPage.Card(MemberContentPage.Heading(summary.CompletedSets.ToString(), 22),
                    MemberContentPage.Text("Sets completed")), 1);
                details.Add(stats);
                if (summary.Improvement is { } improvement)
                    details.Add(MemberContentPage.Card(ExerciseSection.Band("Personal best", "↗", progress: true),
                        MemberContentPage.Text(settings.DescribeImprovement(improvement))));
            }
            catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                details.Add(MemberContentPage.Text("Workout summary unavailable."));
            }
        }
        Loaded += Load;
    }
}
