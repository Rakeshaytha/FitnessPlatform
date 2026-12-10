using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseAnalyticsPage : MemberContentPage
{
    private readonly ExerciseProgressSection progress;

    internal ExerciseAnalyticsPage(MemberTrainingApi api, MemberAppSettings settings,
        Guid exerciseId, string exerciseName, ExerciseAnalyticsScope scope,
        WorkoutSessionExerciseResponse? exercise = null, WorkoutSessionResponse? session = null) : base("Exercise analytics")
    {
        Body.Children.RemoveAt(0);
        Body.Add(Heading(exerciseName, 25));
        if (session is not null)
            Body.Add(Text($"{session.WorkoutDayName} · {session.WorkoutDate:d MMM yyyy}"));
        if (exercise is not null)
        {
            var sets = exercise.Sets.Where(set => set.Status == "Completed").OrderBy(set => set.SetNumber).ToArray();
            Body.Add(ExerciseCardView.Create(Heading(exercise.Status, 16), SavedExerciseSummary.Sets(sets, settings),
                exercise.ExerciseOrder, dayStatus: exercise.Status));
            if (sets.Length > 0)
                Body.Add(SavedExerciseSummary.Insights(exercise, sets, settings, api, scope, showTrend: false));
        }

        var dates = (scope.From, scope.To) switch
        {
            (DateOnly from, DateOnly to) when from == to => $"{from:d MMM yyyy}",
            (DateOnly from, DateOnly to) => $"{from:d MMM yyyy} – {to:d MMM yyyy}",
            (DateOnly from, null) => $"From {from:d MMM yyyy}",
            (null, DateOnly to) => $"Through {to:d MMM yyyy}",
            _ => "Recent finished workouts"
        };
        progress = new ExerciseProgressSection(api, exerciseId, settings, kinetic: true, showToggle: false, scope: scope);
        Body.Add(Card(Heading("Exercise progress", 18), Text(dates), progress));
        KineticLogPage.StyleLog(Body);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await progress.ShowAsync();
    }
}
