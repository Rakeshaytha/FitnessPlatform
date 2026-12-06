using FitnessPlatform.Contracts.Exercises;
using System.Net;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed class PlanWorkoutPage : KineticLogPage
{
    private readonly MemberTrainingApi api;
    private readonly Guid assignmentId;
    private readonly Guid dayId;
    private WorkoutSessionDetailResponse? workout;
    private bool choosingExit;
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
        SetLogLayout(rest);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        api.WorkoutCompletionSynced += OnWorkoutCompletionSynced;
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
        api.WorkoutCompletionSynced -= OnWorkoutCompletionSynced;
        rest.Stop();
        base.OnDisappearing();
    }

    private void OnWorkoutCompletionSynced(WorkoutSessionDetailResponse completed) =>
        Dispatcher.Dispatch(() =>
        {
            if (workout?.Session.Id == completed.Session.Id)
                Show(completed);
        });

    protected override bool OnBackButtonPressed()
    {
        if (workout?.Session.Status is "InProgress" or "Paused")
        {
            _ = ChooseExitAsync();
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private async Task ChooseExitAsync()
    {
        if (choosingExit || workout?.Session.Status is not ("InProgress" or "Paused"))
            return;

        choosingExit = true;
        try
        {
            var choice = await DisplayActionSheetAsync("Leave workout?", "Keep logging", "Discard workout", "Save draft and exit");
            if (choice == "Save draft and exit")
            {
                if (workout.Session.Status == "Paused")
                    await Navigation.PopAsync();
                else
                    await ChangeAsync("pause", exitAfter: true);
            }
            else if (choice == "Discard workout" &&
                await DisplayAlertAsync("Discard workout?", "This workout will be cancelled and cannot be resumed.",
                    "Discard workout", "Keep workout"))
            {
                await ChangeAsync("cancel", exitAfter: true);
            }
        }
        finally
        {
            choosingExit = false;
        }
    }

    private Task OpenAsync() => RunAsync(async () =>
    {
        settings = await api.ReadSettingsAsync();
        rest.ApplySettings(settings);
        var completed = await api.RetryWorkoutCompletionAsync();
        if (completed is not null && (dayId == Guid.Empty || completed.Session.WorkoutPlanDayId == dayId))
        {
            Show(completed);
            await api.HealthWorkoutSync.ExportAfterCompletionAsync(completed.Session);
            return;
        }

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
            StyleLog(Results);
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
        Results.Add(Text(session.WorkoutDate.ToString("ddd, d MMM yyyy")));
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
            Results.Add(WorkoutIcon.Header(Text("Resume workout"), WorkoutIcon.Create("▶", "Resume workout", () => ChangeAsync("resume"), primary: true)));
            Results.Add(TextAction("Leave workout", ChooseExitAsync));
            StyleLog(Results);
            return;
        }

        if (session.Status != "InProgress")
        {
            Results.Add(Text(session.Status == "Completed" ? "Workout saved to history." : "Workout cancelled."));
            if (session.Status == "Completed")
                Results.Add(new WorkoutHighlight(api, session.Id, () => Navigation.PushAsync(new WorkoutAnalyticsPage(api)), settings));
            StyleLog(Results);
            return;
        }

        foreach (var exercise in value.Exercises.OrderBy(item => item.ExerciseOrder))
            Results.Add(ExerciseCard(exercise, value.Exercises.Any(item => item.Status == "InProgress")));

        if (value.Exercises.Any(exercise => exercise.Status == "Completed")
            && value.Exercises.All(exercise => exercise.Status is "Completed" or "Skipped"))
            Results.Add(TextAction("Complete workout", () => ChangeAsync("complete")));

        Results.Add(WorkoutIcon.Header(Text("Workout options"),
            WorkoutIcon.Create("Ⅱ", "Pause workout", () => ChangeAsync("pause")),
            WorkoutIcon.Create("⋯", "Leave workout", ChooseExitAsync)));
        StyleLog(Results);
    }

    private Border ExerciseCard(WorkoutSessionExerciseResponse exercise, bool exerciseRunning)
    {
        var path = $"exercises/{exercise.Id}";
        var mode = ExerciseLoggingDefaults.ResolveMode(exercise.ExerciseName, exercise.ExerciseType, exercise.Equipment, exercise.TrackingMode, exercise.PlannedDurationSeconds);
        var showDistance = mode.ShowsDistance(exercise.Equipment);
        var body = new VerticalStackLayout { Spacing = 8 };
        body.Add(Text(exercise.PlannedDurationSeconds is > 0
            ? $"Target · {exercise.PlannedSets} sets · {settings.FormatTimer(exercise.PlannedDurationSeconds.Value)}"
            : $"Target · {exercise.PlannedSets} sets · {exercise.PlannedReps} reps"));
        body.Add(Text(exercise.Status == "InProgress" ? "In progress" : exercise.Status));
        if (exercise.ImportedHealthSource is { } source)
            body.Add(Text($"Synced from {source}"));
        if (exercise.WearableActivity is not null && exercise.CompletedSets == 0 &&
            exercise.Status is "Pending" or "InProgress")
            body.Add(TextAction("Use synced workout", () => UseSyncedWorkoutAsync(exercise.Id)));

        foreach (var set in exercise.Sets.Where(item => item.Status == "Completed"))
        {
            var metrics = FormatSet(settings, new LoggedExerciseSet(set.ActualReps, set.ActualWeightKg,
                set.ActualDurationSeconds, set.ActualDistanceMeters));
            var summary = new HorizontalStackLayout { Spacing = 8, Children = { CompletedMark(), Text($"Set {set.SetNumber} · {metrics}") } };
            if (exercise.Status != "InProgress")
            {
                body.Add(summary);
                continue;
            }

            var editor = new VerticalStackLayout { Spacing = 6, IsVisible = false };
            var fields = new LoggedSetFields(set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, settings, mode, showDistance: showDistance, savedDistance: set.ActualDistanceMeters);
            var error = Text("");
            editor.Add(fields);
            editor.Add(error);
            editor.Add(fields.SetActions(this, $"Update set {set.SetNumber}", () =>
            {
                if (!fields.TryRead(out var values))
                {
                    error.Text = "Check the set measurements and try again.";
                    return Task.CompletedTask;
                }
                return UpdateSetAsync(exercise.Id, set, values);
            }));
            body.Add(WorkoutIcon.Header(summary, WorkoutIcon.Create("✎", $"Edit set {set.SetNumber}", () =>
            {
                editor.IsVisible = !editor.IsVisible;
                return Task.CompletedTask;
            })));
            body.Add(editor);
        }

        if (exercise.Status == "Pending" && !exerciseRunning)
            body.Add(WorkoutIcon.Header(Text("Start exercise"),
                WorkoutIcon.Create("▶", "Start exercise", () => ChangeAsync($"{path}/start"), primary: true),
                WorkoutIcon.Create("⇄", "Find exercise substitute", () => ChooseSubstitutionAsync(exercise.Id))));

        if (exercise.Status == "InProgress")
        {
            ExerciseElapsedClock? clock = null;
            if (settings.ShowsTimer(WorkoutTimerLevels.Exercise) && exercise.StartedAtUtc is { } started)
            {
                if (!exerciseClocks.TryGetValue(exercise.Id, out clock))
                    exerciseClocks.Add(exercise.Id, clock = new ExerciseElapsedClock(started));
                body.Add(new WorkoutElapsedControl("Exercise time", settings, exerciseClock: clock));
            }
            var previous = new PreviousExerciseSet(api, exercise.ExerciseId, settings, compact: !mode.UsesDuration());
            var pending = exercise.Sets.FirstOrDefault(item => item.Status == "Pending");
            var fields = new LoggedSetFields(pending?.ActualReps, pending?.ActualWeightKg, pending?.ActualDurationSeconds, settings, mode, showTimers: true, rest: rest, exerciseClock: clock, showDistance: showDistance, savedDistance: pending?.ActualDistanceMeters, previous: previous);
            var validation = Text("");
            var entry = new VerticalStackLayout { Spacing = 6, Children = { fields, validation } };
            var canFinish = exercise.CompletedSets > 0 && exercise.PendingSets == 0;
            var target = exercise.PlannedSets;
            var progress = new ProgressBar
            {
                Progress = target > 0 ? Math.Min(1d, exercise.CompletedSets / (double)target) : 0,
                ProgressColor = Color.FromArgb("#A4402A")
            };
            var progressLabel = target > 0 ? $"{exercise.CompletedSets} of {target} sets logged" : $"{exercise.CompletedSets} sets logged";
            var progressView = new VerticalStackLayout { Spacing = 5, Children = { Text(progressLabel), progress } };
            body.Add(canFinish
                ? WorkoutIcon.Header(progressView, TextAction("Complete", () => ChangeAsync($"{path}/complete")))
                : progressView);
            var reachedTarget = canFinish && exercise.CompletedSets >= target;
            entry.IsVisible = !reachedTarget;
            fields.SetTimingActive(!reachedTarget);
            entry.Add(fields.SetActions(this, pending is null ? "Record set" : $"Record set {pending.SetNumber}", () =>
            {
                if (!fields.TryRead(out var values))
                {
                    validation.Text = mode.ValidateSet(null, null, null) ?? "Check the set measurements.";
                    return Task.CompletedTask;
                }
                fields.StopTiming();
                return RecordSetAsync(exercise.Id, pending?.Id, values);
            }, () => ExerciseOptionsAsync(path, exercise.Id, pending?.Id), showLabel: true));
            if (reachedTarget)
            {
                var addSet = new Button { Text = "Add New Set", HorizontalOptions = LayoutOptions.Start, MinimumHeightRequest = 48 };
                addSet.Clicked += (_, _) =>
                {
                    addSet.IsVisible = false;
                    entry.IsVisible = true;
                    fields.SetTimingActive(true);
                };
                body.Add(addSet);
            }
            body.Add(entry);
        }
        else if (exercise.Status == "Pending")
        {
            body.Add(WorkoutIcon.Create("⋯", "More exercise actions", () => ExerciseOptionsAsync(path, exercise.Id, null)));
        }

        var card = Card(Heading(exercise.ExerciseName, 21), body, new ExerciseProgressSection(api, exercise.ExerciseId, settings, kinetic: true));
        if (exercise.Status == "InProgress")
            card.StrokeThickness = 2;
        return card;
    }

    private Task UseSyncedWorkoutAsync(Guid exerciseId) => RunAsync(async () =>
    {
        var path = $"{SessionPath}/exercises/{exerciseId}/synced-workouts";
        var candidates = await api.GetAsync<List<SyncedWorkoutOption>>(path);
        if (candidates.Count == 0)
        {
            await DisplayAlertAsync("No matching workout", "Import a matching workout for this day from Connected workouts, or continue with manual logging.", "OK");
            return;
        }

        var choices = candidates.Select((item, index) =>
            $"{index + 1}. {item.Source} · {DateTime.SpecifyKind(item.StartedAtUtc, DateTimeKind.Utc).ToLocalTime():t} · " +
            settings.FormatTimer(item.DurationSeconds) +
            (item.DistanceMeters is decimal distance ? $" · {settings.FormatDistance(distance)}" : "")).ToArray();
        var choice = await DisplayActionSheetAsync("Use synced workout", "Cancel", null, choices);
        var selected = Array.IndexOf(choices, choice);
        if (selected < 0) return;

        var updated = await api.PostAsync<WorkoutSessionDetailResponse>(path,
            new UseSyncedWorkoutRequest(candidates[selected].Id, Version));
        rest.Stop();
        Show(updated);
    }, "Could not apply the synced workout. Reload the plan and try again.");

    private async Task ExerciseOptionsAsync(string path, Guid exerciseId, Guid? pendingSetId)
    {
        var options = new List<string> { "Skip exercise" };
        if (pendingSetId.HasValue) options.Add("Delete pending set");
        var choice = await DisplayActionSheetAsync("Exercise options", "Cancel", null, options.ToArray());
        if (choice == "Skip exercise")
            await ChangeAsync($"{path}/skip");
        else if (choice == "Delete pending set" && pendingSetId is Guid setId)
            await DeleteSetAsync(exerciseId, setId);
    }

    private string SessionPath => $"{MemberTrainingApi.SessionsPath}/{workout!.Session.Id}";
    private string Version => workout!.Session.RowVersion;

    private Task ChooseSubstitutionAsync(Guid exerciseId) => RunAsync(async () =>
    {
        var path = $"{SessionPath}/exercises/{exerciseId}/substitutions";
        var master = await api.GetAsync<WorkoutSubstitutionMaster>($"{path}?master=true");
        if (string.IsNullOrWhiteSpace(master.MovementPattern))
        {
            await DisplayAlertAsync("No compatible substitutes", "This exercise has no movement pattern in the catalog.", "OK");
            return;
        }

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (master.Equipment.Count > 0)
        {
            while (true)
            {
                var options = master.Equipment.Select(item => selected.Contains(item) ? $"✓ {item}" : item).ToArray();
                var pick = await DisplayActionSheetAsync($"Available equipment · {master.MovementPattern}", "Keep exercise",
                    null, ["Find substitutes", .. options]);
                if (pick == "Find substitutes") break;
                var optionIndex = Array.IndexOf(options, pick);
                if (optionIndex < 0) return;
                var item = master.Equipment[optionIndex];
                if (!selected.Remove(item)) selected.Add(item);
            }
        }

        var equipment = selected.ToArray();
        var query = string.Join("&", equipment.Select(item => $"equipment={Uri.EscapeDataString(item)}"));
        var choices = await api.GetAsync<List<GymExerciseOption>>(query.Length == 0 ? path : $"{path}?{query}");
        if (choices.Count == 0)
        {
            await DisplayAlertAsync("No compatible substitutes", "Try another equipment selection.", "OK");
            return;
        }

        var labels = choices.Select((option, index) => $"{index + 1}. {option.Name}").ToArray();
        var choice = await DisplayActionSheetAsync("Replace this exercise for this workout", "Keep exercise", null, labels);
        var index = Array.IndexOf(labels, choice);
        if (index < 0) return;

        Show(await api.PostAsync<WorkoutSessionDetailResponse>(path,
            new ApplyWorkoutSubstitutionRequest(choices[index].Id, Version, equipment)));
    }, "Could not substitute the exercise. Reload the workout and try again.");

    private Task ChangeAsync(string action, bool exitAfter = false) => RunAsync(async () =>
    {
        var updated = action == "complete"
            ? await api.CompleteWorkoutAsync(workout!.Session.Id, Version)
            : await api.PostAsync<WorkoutSessionDetailResponse>($"{SessionPath}/{action}",
                new WorkoutSessionConcurrencyRequest { RowVersion = Version });
        if (updated is null)
        {
            rest.Stop();
            Results.Children.Clear();
            Results.Add(Text("Workout completion is pending. RepPath will retry when the connection returns."));
            return;
        }

        Show(updated);
        if (action == "complete") await api.HealthWorkoutSync.ExportAfterCompletionAsync(updated.Session);
        if (exitAfter) await Navigation.PopAsync();
    }, "Could not update the workout. Reload it and try again.");

    private Task UpdateSetAsync(Guid exerciseId, WorkoutSessionSetResponse set, LoggedExerciseSet values) => RunAsync(async () =>
    {
        Show(await api.PutAsync<WorkoutSessionDetailResponse>($"{SessionPath}/exercises/{exerciseId}/sets/{set.Id}", new UpdateWorkoutSessionSetRequest
        {
            SetType = set.SetType, ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds,
            ActualDistanceMeters = values.DistanceMeters ?? set.ActualDistanceMeters, ActualRestSeconds = set.ActualRestSeconds, Rpe = set.Rpe,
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
                ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds, ActualDistanceMeters = values.DistanceMeters,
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
                    ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds, ActualDistanceMeters = values.DistanceMeters,
                    RowVersion = Version
                });
            rest.StartIfEnabled(completed.Exercises.Single(item => item.Id == exerciseId).PlannedRestSeconds);
            Show(completed);
        }
    }, "Could not record the set. Reload the workout before retrying.");
}
