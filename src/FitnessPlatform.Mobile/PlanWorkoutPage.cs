using System.Net;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class PlanWorkoutPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Guid assignmentId;
    private readonly Guid dayId;
    private WorkoutSessionDetailResponse? workout;
    private MemberAppSettings settings = new();
    private readonly WorkoutRestCountdown rest = new();
    private readonly Dictionary<Guid, ExerciseElapsedClock> exerciseClocks = new();

    public PlanWorkoutPage(MemberTrainingApi api, Guid assignmentId = default, Guid dayId = default) : base("Log workout")
    {
        this.api = api;
        this.assignmentId = assignmentId;
        this.dayId = dayId;
        Body.Add(rest);
        Body.Add(TextAction("Reload workout", OpenAsync));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (workout is null)
            await OpenAsync();
        else
            await RunAsync(async () =>
            {
                var latest = await api.ReadSettingsAsync();
                if (settings == latest) return;
                settings = latest;
                rest.ApplySettings(settings);
                Show(workout);
            }, "Could not refresh workout settings.");
    }

    protected override void OnDisappearing()
    {
        rest.Stop();
        base.OnDisappearing();
    }

    private Task OpenAsync() => RunAsync(async () =>
    {
        settings = await api.ReadSettingsAsync();
        rest.ApplySettings(settings);
        var active = await api.GetOptionalAsync<WorkoutSessionDetailResponse>($"{MemberTrainingApi.SessionsPath}/active");
        if (active is not null)
        {
            Show(active);
            return;
        }

        if (workout is not null || dayId == Guid.Empty)
        {
            Results.Children.Clear();
            Results.Add(Text("No unfinished workout."));
            return;
        }

        try
        {
            Show(await api.PostAsync<WorkoutSessionDetailResponse>($"{MemberTrainingApi.SessionsPath}/start",
                new StartWorkoutSessionRequest
                {
                    MemberWorkoutPlanAssignmentId = assignmentId, WorkoutPlanDayId = dayId,
                    TimeZoneId = TimeZoneInfo.Local.Id
                }));
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Conflict)
        {
            active = await api.GetOptionalAsync<WorkoutSessionDetailResponse>($"{MemberTrainingApi.SessionsPath}/active");
            if (active is null)
                throw;
            Show(active);
        }
    }, "Could not open the workout. Check your connection and try again.");

    private void Show(WorkoutSessionDetailResponse value)
    {
        workout = value;
        var session = value.Session;
        if (session.Status != "InProgress") rest.Stop();
        Results.Children.Clear();
        Results.Add(Heading(session.WorkoutDayName, 22));
        if (settings.ShowsTimer(WorkoutTimerLevels.Workout) && session.Status is "InProgress" or "Paused")
        {
            Results.Add(new WorkoutElapsedControl("Workout time", settings,
                startedAtUtc: session.StartedAtUtc, endedAtUtc: session.PausedAtUtc,
                excludedSeconds: session.TotalPausedSeconds));
        }
        if (dayId != Guid.Empty && session.WorkoutPlanDayId != dayId && session.Status is "InProgress" or "Paused")
            Results.Add(Text("You already have an unfinished workout. Finish it before starting another training day."));

        if (session.Status == "Paused")
        {
            Results.Add(TextAction("Resume workout", () => ChangeAsync("resume")));
            return;
        }

        if (session.Status != "InProgress")
        {
            Results.Add(Text(session.Status == "Completed" ? "Workout saved to history." : "Workout cancelled."));
            if (session.Status == "Completed")
                Results.Add(new WorkoutHighlight(api, session.Id, () => Navigation.PushAsync(new WorkoutAnalyticsPage(api)), settings));
            return;
        }

        foreach (var exercise in value.Exercises.OrderBy(item => item.ExerciseOrder))
            Results.Add(ExerciseCard(exercise, value.Exercises.Any(item => item.Status == "InProgress")));

        if (value.Exercises.Any(exercise => exercise.Status == "Completed")
            && value.Exercises.All(exercise => exercise.Status is "Completed" or "Skipped"))
            Results.Add(TextAction("Finish workout", () => ChangeAsync("complete")));

        Results.Add(TextAction("Pause workout", () => ChangeAsync("pause")));
        Results.Add(TextAction("Cancel workout", async () =>
        {
            if (await DisplayAlertAsync("Cancel workout?", "The session will be marked as cancelled.", "Cancel workout", "Keep workout"))
                await ChangeAsync("cancel");
        }));
    }

    private Border ExerciseCard(WorkoutSessionExerciseResponse exercise, bool exerciseRunning)
    {
        var path = $"exercises/{exercise.Id}";
        var body = new VerticalStackLayout { Spacing = 8 };
        body.Add(Text(exercise.PlannedDurationSeconds is > 0
            ? $"Target · {exercise.PlannedSets} sets · {exercise.PlannedDurationSeconds} sec"
            : $"Target · {exercise.PlannedSets} sets · {exercise.PlannedReps} reps"));
        body.Add(Text(exercise.Status == "InProgress" ? "In progress" : exercise.Status));
        foreach (var set in exercise.Sets.Where(item => item.Status == "Completed"))
        {
            var metrics = new List<string>();
            if (set.ActualReps is int reps) metrics.Add($"{reps} reps");
            if (set.ActualWeightKg is decimal weight) metrics.Add($"{settings.DisplayWeight(weight):0.###} {settings.WeightUnit}");
            if (set.ActualDurationSeconds is int duration) metrics.Add($"{duration} sec");
            var summary = Text($"Set {set.SetNumber} · {string.Join(" · ", metrics)}");
            if (exercise.Status != "InProgress")
            {
                body.Add(summary);
                continue;
            }

            var editor = new VerticalStackLayout { Spacing = 6, IsVisible = false };
            var fields = new LoggedSetFields(set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, settings, exercise.PlannedDurationSeconds is > 0);
            var error = Text("");
            editor.Add(fields);
            editor.Add(error);
            editor.Add(TextAction($"Update set {set.SetNumber}", () =>
            {
                if (!fields.TryRead(out var values, set.ActualDistanceMeters > 0))
                {
                    error.Text = "Check the set measurements and try again.";
                    return Task.CompletedTask;
                }
                return UpdateSetAsync(exercise.Id, set, values);
            }));
            body.Add(summary);
            body.Add(TextAction($"Edit set {set.SetNumber}", () =>
            {
                editor.IsVisible = !editor.IsVisible;
                return Task.CompletedTask;
            }));
            body.Add(editor);
        }

        if (exercise.Status == "Pending" && !exerciseRunning)
            body.Add(TextAction("Start exercise", () => ChangeAsync($"{path}/start")));

        if (exercise.Status == "InProgress")
        {
            ExerciseElapsedClock? clock = null;
            if (settings.ShowsTimer(WorkoutTimerLevels.Exercise) && exercise.StartedAtUtc is { } started)
            {
                if (!exerciseClocks.TryGetValue(exercise.Id, out clock))
                    exerciseClocks.Add(exercise.Id, clock = new ExerciseElapsedClock(started));
                body.Add(new WorkoutElapsedControl("Exercise time", settings, exerciseClock: clock));
            }
            body.Add(new PreviousExerciseSet(api, exercise.ExerciseId, settings));
            var pending = exercise.Sets.FirstOrDefault(item => item.Status == "Pending");
            var fields = new LoggedSetFields(pending?.ActualReps, pending?.ActualWeightKg, pending?.ActualDurationSeconds, settings, exercise.PlannedDurationSeconds is > 0, showTimers: true, isResting: () => rest.IsResting, exerciseClock: clock);
            var validation = Text("");
            body.Add(fields);
            body.Add(validation);
            var record = TextAction(pending is null ? "Add and record set" : $"Record set {pending.SetNumber}", () =>
            {
                fields.StopTiming();
                if (!fields.TryRead(out var values))
                {
                    validation.Text = "Enter positive reps or duration. Weight is optional.";
                    return Task.CompletedTask;
                }
                return RecordSetAsync(exercise.Id, pending?.Id, values);
            });
            body.Add(record);
            if (pending is not null)
                body.Add(TextAction($"Delete pending set {pending.SetNumber}", () => DeleteSetAsync(exercise.Id, pending.Id)));
            if (exercise.CompletedSets > 0 && exercise.PendingSets == 0)
                body.Add(TextAction("Finish exercise", () => ChangeAsync($"{path}/complete")));
        }

        if (exercise.Status is "Pending" or "InProgress")
            body.Add(TextAction("Skip exercise", () => ChangeAsync($"{path}/skip")));

        return Card(Heading(exercise.ExerciseName), new ExerciseProgressSection(api, exercise.ExerciseId, settings), body);
    }

    private string SessionPath => $"{MemberTrainingApi.SessionsPath}/{workout!.Session.Id}";
    private string Version => workout!.Session.RowVersion;

    private Task ChangeAsync(string action) => RunAsync(async () =>
    {
        Show(await api.PostAsync<WorkoutSessionDetailResponse>($"{SessionPath}/{action}",
            new WorkoutSessionConcurrencyRequest { RowVersion = Version }));
    }, "Could not update the workout. Reload it and try again.");

    private Task UpdateSetAsync(Guid exerciseId, WorkoutSessionSetResponse set, LoggedExerciseSet values) => RunAsync(async () =>
    {
        Show(await api.PutAsync<WorkoutSessionDetailResponse>($"{SessionPath}/exercises/{exerciseId}/sets/{set.Id}", new UpdateWorkoutSessionSetRequest
        {
            SetType = set.SetType, ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds,
            ActualDistanceMeters = set.ActualDistanceMeters, ActualRestSeconds = set.ActualRestSeconds, Rpe = set.Rpe,
            Notes = set.Notes, RowVersion = Version
        }));
    }, "Could not update the set. Reload the workout and try again.");

    private Task DeleteSetAsync(Guid exerciseId, Guid setId) => RunAsync(async () =>
    {
        if (!await DisplayAlertAsync("Delete this set?", "The pending set will be removed.", "Delete", "Keep set"))
            return;
        Show(await api.DeleteAsync<WorkoutSessionDetailResponse>($"{SessionPath}/exercises/{exerciseId}/sets/{setId}",
            new WorkoutSessionConcurrencyRequest { RowVersion = Version }));
    }, "Could not delete the set. Reload the workout and try again.");

    private Task RecordSetAsync(Guid exerciseId, Guid? pendingId, LoggedExerciseSet values) => RunAsync(async () =>
    {
        var setsPath = $"{SessionPath}/exercises/{exerciseId}/sets";
        if (pendingId is null)
        {
            var updated = await api.PostAsync<WorkoutSessionDetailResponse>(setsPath, new AddWorkoutSessionSetRequest
            {
                ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds,
                RowVersion = Version
            });
            Show(updated);
            pendingId = updated.Exercises.Single(item => item.Id == exerciseId).Sets
                .Where(item => item.Status == "Pending").MaxBy(item => item.SetNumber)?.Id;
        }

        if (pendingId is Guid setId)
        {
            var completed = await api.PostAsync<WorkoutSessionDetailResponse>($"{setsPath}/{setId}/complete",
                new CompleteWorkoutSessionSetRequest
                {
                    ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds,
                    RowVersion = Version
                });
            rest.StartIfEnabled(completed.Exercises.Single(item => item.Id == exerciseId).PlannedRestSeconds);
            Show(completed);
        }
    }, "Could not record the set. Reload the workout before retrying.");
}
