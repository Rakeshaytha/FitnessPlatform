using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class PreviousExerciseSet : Label
{
    public PreviousExerciseSet(MemberTrainingApi api, Guid exerciseId, MemberAppSettings settings)
    {
        async void Load(object? sender, EventArgs args)
        {
            Loaded -= Load;
            try
            {
                var sets = await api.GetAsync<List<WorkoutExerciseTrendPoint>>(
                    $"{MemberTrainingApi.SessionsPath}/exercises/{exerciseId}/trend");
                Text = sets.FirstOrDefault() is { } previous
                    ? $"Last workout · {settings.DescribeSet(previous)} · {previous.Date:d MMM yyyy}"
                    : "First session";
            }
            catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                Text = "Previous set unavailable.";
            }
        }
        FontSize = 13;
        Loaded += Load;
    }
}

internal sealed class WorkoutHighlight : VerticalStackLayout
{
    public WorkoutHighlight(MemberTrainingApi api, Guid sessionId, Func<Task> openAnalytics, MemberAppSettings settings)
    {
        Spacing = 8;
        var details = new Label { IsVisible = false };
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
                details.Text = $"{summary.CompletedExercises} completed exercises · {summary.CompletedSets} completed sets";
                if (summary.Improvement is { } improvement)
                    details.Text += $"\nPersonal best at this weight · {settings.DescribeImprovement(improvement)}";
                details.IsVisible = true;
            }
            catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                details.Text = "Workout summary unavailable.";
                details.IsVisible = true;
            }
        }
        Loaded += Load;
    }
}
