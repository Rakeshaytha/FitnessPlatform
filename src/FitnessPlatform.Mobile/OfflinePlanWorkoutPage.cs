using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class OfflinePlanWorkoutPage(MemberTrainingApi api, OfflineTrainingPlan plan, OfflineTrainingDay day)
    : MemberContentPage("Offline workout")
{
    private readonly VerticalStackLayout workout = new() { Spacing = 12 };
    private OfflinePlanWorkoutDraft? draft;
    private MemberAppSettings settings = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (draft is not null) return;
        if (!Body.Children.Contains(workout))
        {
            Body.Add(workout);
            AddResults();
        }
        await RunAsync(async () =>
        {
            if (!api.CanOpenOffline) throw new HttpRequestException("Sign in online to refresh this workout.");
            settings = await api.ReadSettingsAsync();
            draft = await api.OpenOfflinePlanWorkoutAsync(plan, day);
            Render();
        }, "Could not start the offline workout.");
    }

    private void Render()
    {
        if (draft is not { } current) return;
        workout.Children.Clear();
        workout.Add(Heading(day.Name));
        if (current.FinishedAt.HasValue)
        {
            workout.Add(Text("Workout saved on this device · pending sync"));
            workout.Add(TextAction("Back to training days", () => Navigation.PopAsync()));
            return;
        }

        foreach (var exercise in day.Exercises)
        {
            var mode = Enum.Parse<ExerciseSetMode>(exercise.Mode!);
            LoggedSetFields CreateFields() => new(settings: settings, mode: mode, showTimers: false, showDistance: exercise.ShowDistance);
            var fields = CreateFields();
            var editor = new ContentView { Content = fields };
            var count = Text(CountFor(exercise.Id));
            var button = TextAction("Save set offline", () => RunAsync(async () =>
            {
                if (!fields.TryRead(out var set))
                {
                    await DisplayAlertAsync("Check set measurements", "Enter the required values before saving.", "OK");
                    return;
                }
                draft = await api.AddOfflinePlanSetAsync(current.SessionId, exercise.Id, set);
                count.Text = CountFor(exercise.Id);
                fields = CreateFields();
                editor.Content = fields;
            }, "Could not save this set locally."));
            workout.Add(Card(Heading(exercise.Name, 17), count, editor, button));
        }

        workout.Add(TextAction("Finish offline workout", () => RunAsync(async () =>
        {
            if (draft!.Exercises.Count == 0)
            {
                await DisplayAlertAsync("Log a set first", "Save at least one set before finishing.", "OK");
                return;
            }
            if (day.Exercises.Any(exercise => draft.Exercises.All(item => item.PlanExerciseId != exercise.Id)) &&
                !await DisplayAlertAsync("Finish workout?", "Exercises without sets will be marked skipped.", "Finish", "Keep logging"))
                return;

            await api.FinishOfflinePlanWorkoutAsync(current.SessionId);
            draft = draft with { FinishedAt = DateTimeOffset.UtcNow };
            Render();
        }, "Could not finish this workout locally.")));
    }

    private string CountFor(Guid exerciseId) =>
        $"{draft?.Exercises.FirstOrDefault(item => item.PlanExerciseId == exerciseId)?.Sets.Count ?? 0} sets saved";
}
