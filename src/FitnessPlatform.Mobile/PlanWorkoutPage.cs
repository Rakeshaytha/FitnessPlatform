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
    private readonly WorkoutSessionDetailResponse? initialWorkout;
    private readonly Guid? singleExercise;
    private readonly Action<WorkoutSessionDetailResponse>? onChanged;
    private WorkoutSessionDetailResponse? workout;
    private bool choosingExit;
    private Guid? focusedExercise;
    private Guid? restingExercise;
    private (Guid Exercise, Guid? Set, LoggedSetFields Fields)? focusedFields;
    private readonly Dictionary<(Guid Exercise, Guid? Set), LoggedSetFields.Draft> setDrafts = [];
    private MemberAppSettings settings = new();
    private readonly WorkoutRestCountdown rest = new();
    private readonly Button reload;
    private readonly Dictionary<Guid, ExerciseElapsedClock> exerciseClocks = new();

    public PlanWorkoutPage(MemberTrainingApi api, Guid assignmentId = default, Guid dayId = default,
        WorkoutSessionDetailResponse? initialWorkout = null, Guid? singleExercise = null,
        Action<WorkoutSessionDetailResponse>? onChanged = null)
        : base(singleExercise.HasValue ? "Exercise Log" : "Training day")
    {
        this.api = api;
        this.assignmentId = assignmentId;
        this.dayId = dayId;
        this.initialWorkout = initialWorkout;
        this.singleExercise = singleExercise;
        this.onChanged = onChanged;
        Resources.Add(WorkoutActionStyles.Sheet);
        Body.Add(rest);
        if (singleExercise.HasValue) Body.Children.RemoveAt(0);
        reload = TextAction("Reload workout", OpenAsync);
        Body.Add(reload);
        AddResults();
        SetLogLayout(rest);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        api.WorkoutCompletionSynced -= OnWorkoutCompletionSynced;
        api.WorkoutCompletionSynced += OnWorkoutCompletionSynced;
        if (choosingExit || AppControls.HasOpenPanel(this)) return;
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
        if (!AppControls.HasOpenPanel(this)) rest.Stop();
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
        if (!singleExercise.HasValue && workout?.Session.Status is "InProgress" or "Paused")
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
            if (workout.Session.Status == "Paused")
                await Navigation.PopAsync();
            else
                await ChangeAsync("pause", exitAfter: true);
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

        if (singleExercise.HasValue && initialWorkout is not null)
        {
            var latest = await api.GetAsync<WorkoutSessionDetailResponse>($"{MemberTrainingApi.SessionsPath}/{initialWorkout.Session.Id}");
            if (latest.Session.Status == "InProgress" &&
                latest.Exercises.FirstOrDefault(item => item.Id == singleExercise)?.Status == "Pending")
            {
                latest = await api.PostAsync<WorkoutSessionDetailResponse>(
                    $"{MemberTrainingApi.SessionsPath}/{latest.Session.Id}/exercises/{singleExercise}/start",
                    new WorkoutSessionConcurrencyRequest { RowVersion = latest.Session.RowVersion, AllowIndependentExercises = true });
            }
            Show(latest);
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
                    AllowIndependentExercises = true,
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
        SaveFocusedDraft();
        if (workout?.Session.Id != value.Session.Id)
        {
            focusedExercise = singleExercise;
            restingExercise = null;
            setDrafts.Clear();
        }
        workout = value;
        onChanged?.Invoke(value);
        if (!singleExercise.HasValue && value.Session.AllowFreestyle &&
            !value.Exercises.Any(item => item.Id == focusedExercise && item.Status == "InProgress"))
            focusedExercise = value.Exercises.FirstOrDefault(item => item.Status == "InProgress")?.Id;
        var session = value.Session;
        if (session.Status != "InProgress") rest.Stop();
        Results.Children.Clear();
        var savedExercise = singleExercise is Guid selectedId
            ? value.Exercises.FirstOrDefault(item => item.Id == selectedId && item.Status == "Completed")
            : null;
        reload.IsVisible = savedExercise is null;
        rest.IsVisible = savedExercise is null && settings.ShowsTimer(WorkoutTimerLevels.Rest);
        if (savedExercise is not null)
        {
            Title = "Exercise Summary";
            rest.Stop();
            Results.Add(new Label { Text = $"{session.WorkoutDayName} · {session.WorkoutDate:dddd, d MMM yyyy}", FontSize = 14 });
            var sets = savedExercise.Sets.Where(set => set.Status == "Completed").OrderBy(set => set.SetNumber).ToArray();
            Results.Add(SavedExerciseCard(savedExercise, sets));
            Results.Add(SavedExerciseSummary.Insights(savedExercise, sets, settings, api,
                new(AssignmentId: session.MemberWorkoutPlanAssignmentId)));
            StyleLog(Results);
            return;
        }

        if (singleExercise.HasValue) Title = "Exercise Log";
        Results.Add(Text(session.WorkoutDate.ToString("ddd, d MMM yyyy")));
        var heading = Heading(session.WorkoutDayName, 22);
        if (!singleExercise.HasValue && session.Status is "InProgress" or "Paused")
        {
            var paused = session.Status == "Paused";
            var pause = AppControls.Action(paused ? "Resume" : "Pause",
                () => ChangeAsync(paused ? "resume" : "pause"), primary: false);
            Results.Add(!paused && WorkoutDayLogging.CanFinish(value)
                ? WorkoutIcon.Header(heading, pause, AppControls.Action("Finish", FinishAsync, primary: true))
                : WorkoutIcon.Header(heading, pause));
        }
        else
            Results.Add(heading);
        if (!singleExercise.HasValue && settings.ShowsTimer(WorkoutTimerLevels.Workout) && session.Status is "InProgress" or "Paused")
        {
            Results.Add(new WorkoutElapsedControl("Workout time", settings,
                startedAtUtc: session.StartedAtUtc, endedAtUtc: session.PausedAtUtc,
                excludedSeconds: session.TotalPausedSeconds));
        }
        if (dayId != Guid.Empty && session.WorkoutPlanDayId != dayId && session.Status is "InProgress" or "Paused")
            Results.Add(Text("You already have an unfinished workout. Finish it before starting another training day."));

        if (session.Status == "Paused")
        {
            if (singleExercise.HasValue)
                Results.Add(TextAction("Resume workout", () => ChangeAsync("resume")));
            Results.Add(TextAction("Leave workout", ChooseExitAsync));
            StyleLog(Results);
            return;
        }

        if (session.Status != "InProgress")
        {
            Results.Add(Text(session.Status == "Completed" ? "Workout saved to history." : "Workout cancelled."));
            if (session.Status == "Completed")
            {
                if (WorkoutRecap.From(value) is { } recap) Results.Add(RecapCard(recap, session));
                Results.Add(new WorkoutHighlight(api, session.Id, () => Navigation.PushAsync(new WorkoutAnalyticsPage(api)), settings));
            }
            StyleLog(Results);
            return;
        }

        var exerciseRunning = value.Exercises.Any(item => item.Status == "InProgress");
        if (singleExercise is Guid selected)
        {
            var exercise = value.Exercises.FirstOrDefault(item => item.Id == selected);
            if (exercise is not null)
            {
                Results.Add(ExerciseCard(exercise, exerciseRunning, exercise.ExerciseOrder));
                if (exercise.Status == "InProgress" && exercise.CompletedSets > 0 && exercise.PendingSets == 0)
                    Results.Add(TextAction("Finish exercise", () =>
                        ChangeAsync($"exercises/{exercise.Id}/complete", exitAfter: true)));
            }
            StyleLog(Results);
            return;
        }

        Results.Add(Text("Choose an exercise to log your sets."));
        foreach (var exercise in value.Exercises.OrderBy(item => item.ExerciseOrder))
        {
            var id = exercise.Id;
            var open = AppControls.Action("Open exercise", () =>
                Navigation.PushAsync(new PlanWorkoutPage(api, assignmentId, dayId, workout, id, Show)), primary: false);
            Results.Add(ExerciseCardView.Create(WorkoutIcon.Header(Heading(exercise.ExerciseName, 16), open),
                ExerciseCardView.DayStatus(exercise), dayStatus: exercise.Status));
        }

        StyleLog(Results);
    }

    private View RecapCard(WorkoutRecap recap, WorkoutSessionResponse session)
    {
        var card = new VerticalStackLayout { Spacing = 8 };
        card.Add(Heading("Workout recap", 19));
        card.Add(Heading(recap.ExerciseName, 16));
        card.Add(Text(recap.Evidence(settings.DisplayWeight, settings.WeightUnit)));
        if (recap.Target(settings.DisplayWeight, settings.WeightUnit) is { } target)
        {
            card.Add(Text(target));
            var key = WorkoutRecap.TargetKey(session.UserProfileId, recap.ExerciseId);
            var saved = Text(Preferences.Default.Get(key, "") == target ? "Target saved on this device." : "");
            card.Add(TextAction("Use next time", () =>
            {
                Preferences.Default.Set(key, target);
                saved.Text = "Target saved on this device.";
                return Task.CompletedTask;
            }));
            card.Add(saved);
        }
        card.Add(new WorkoutAiConsentView(api, session.Id));
        return Card(card);
    }

    private Border ExerciseCard(WorkoutSessionExerciseResponse exercise, bool exerciseRunning, int position)
    {
        var path = $"exercises/{exercise.Id}";
        var mode = ExerciseLoggingDefaults.ResolveMode(exercise.ExerciseName, exercise.ExerciseType, exercise.Equipment, exercise.TrackingMode, exercise.PlannedDurationSeconds);
        var showDistance = mode.ShowsDistance(exercise.Equipment);
        var body = new VerticalStackLayout { Spacing = 8 };
        var targetLabel = Text(exercise.PlannedDurationSeconds is > 0
            ? $"Target · {exercise.PlannedSets} sets · {settings.FormatTimer(exercise.PlannedDurationSeconds.Value)}"
                        : $"Target · {exercise.PlannedSets} sets · {exercise.PlannedReps} reps");
        var guide = ExerciseFormGuide.GuideButton(this, api, exercise.ExerciseId, exercise.ExerciseName, exercise.ImageUrl,
            exercise.ExerciseInstructions, exercise.MuscleGroup);
        body.Add(WorkoutIcon.Header(targetLabel, guide));
        if (workout is { } active && exercise.Status is "Pending" or "InProgress")
        {
            var key = WorkoutRecap.TargetKey(active.Session.UserProfileId, exercise.ExerciseId);
            var nextTarget = Preferences.Default.Get(key, "");
            if (!string.IsNullOrWhiteSpace(nextTarget))
            {
                var guidance = Text(nextTarget);
                var clear = TextAction("Clear saved target", () =>
                {
                    Preferences.Default.Remove(key);
                    guidance.IsVisible = false;
                    return Task.CompletedTask;
                });
                clear.Clicked += (_, _) => clear.IsVisible = false;
                body.Add(guidance);
                body.Add(clear);
            }
        }
        var status = exercise.Status switch
        {
            "Pending" => exerciseRunning ? "Up next" : "Ready to start",
            "InProgress" => "In progress",
            _ => exercise.Status
        };
        body.Add(new Border
        {
            HorizontalOptions = LayoutOptions.Start, StyleId = exercise.Status == "InProgress" ? "ExerciseLogStatusChip" : null,
            BackgroundColor = exercise.Status == "InProgress" ? Color.FromArgb("#163224") : KineticLogPage.Surface,
            StrokeThickness = 0, Padding = new Thickness(8, 3),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = new Label { Text = status, FontSize = 13, FontAttributes = FontAttributes.Bold,
                StyleId = exercise.Status == "InProgress" ? "ActiveExerciseStatus" : null }
        });
        if (exercise.ImportedHealthSource is { } source)
            body.Add(Text($"Synced from {source}"));
        if (exercise.WearableActivity is not null && exercise.CompletedSets == 0 &&
            exercise.Status is "Pending" or "InProgress")
            body.Add(TextAction("Use synced workout", () => UseSyncedWorkoutAsync(exercise.Id)));

        var freestyle = workout?.Session.AllowFreestyle == true;
        if (freestyle && exercise.Status == "InProgress" && focusedExercise != exercise.Id)
        {
            body.Add(Text($"{exercise.CompletedSets} of {exercise.PlannedSets} sets logged"));
            body.Add(AppControls.Action("Log set", () =>
            {
                focusedExercise = exercise.Id;
                Show(workout!);
                return Task.CompletedTask;
            }, primary: false));
            return TwoSidedExerciseCard(exercise, position, body, active: false);
        }

        var completedSets = new VerticalStackLayout { Spacing = 6 };
        if (exercise.Sets.Any(set => set.Status == "Completed"))
        {
            completedSets.Add(Heading("Completed sets", 16));
            body.Add(completedSets);
        }
        foreach (var set in exercise.Sets.Where(item => item.Status == "Completed"))
        {
            var metrics = FormatSet(settings, new LoggedExerciseSet(set.ActualReps, set.ActualWeightKg,
                set.ActualDurationSeconds, set.ActualDistanceMeters));
            var summary = Text($"Set {set.SetNumber} · {metrics}");
            if (exercise.Status != "InProgress")
            {
                completedSets.Add(SavedSetRow(summary));
                continue;
            }

            var editor = new VerticalStackLayout { Spacing = 6, IsVisible = false };
            var fields = new LoggedSetFields(set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, settings, mode, showDistance: showDistance, savedDistance: set.ActualDistanceMeters, savedRpe: set.Rpe, savedNotes: set.Notes);
            var error = Text("");
            editor.Add(fields);
            editor.Add(error);
            editor.Add(fields.SetActions($"Update set {set.SetNumber}", () =>
            {
                if (!fields.TryRead(out var values))
                {
                    error.Text = "Check the set measurements and try again.";
                    return Task.CompletedTask;
                }
                return UpdateSetAsync(exercise.Id, set, values);
            }));
            completedSets.Add(SavedSetRow(summary, WorkoutIcon.Create("✎", $"Edit set {set.SetNumber}", () =>
            {
                editor.IsVisible = !editor.IsVisible;
                return Task.CompletedTask;
            })));
            completedSets.Add(editor);
        }

        if (exercise.Status == "Pending" && (!exerciseRunning || freestyle))
        {
            var start = AppControls.Action("Start exercise", () => ChangeAsync($"{path}/start", focusAfter: exercise.Id));
            start.ImageSource = WorkoutIcon.Image("▶");
            body.Add(start);
            var feedback = new Label { FontSize = 13, IsVisible = false };
            var alternatives = WorkoutActionStyles.Substitute(() => ChooseSubstitutionAsync(exercise.Id, feedback));
            var options = WorkoutActionStyles.Skip(() => ChangeAsync($"{path}/skip"));
            var secondary = new Grid { ColumnSpacing = 8,
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
            secondary.Add(alternatives, 0);
            secondary.Add(options, 1);
            body.Add(secondary);
            body.Add(feedback);
        }

        if (exercise.Status == "InProgress")
        {
            ExerciseElapsedClock? clock = null;
            if (settings.ShowsTimer(WorkoutTimerLevels.Exercise) && exercise.StartedAtUtc is { } started)
            {
                if (!exerciseClocks.TryGetValue(exercise.Id, out clock))
                    exerciseClocks.Add(exercise.Id, clock = new ExerciseElapsedClock(started));
            }
            var previous = new PreviousExerciseSet(api, exercise.ExerciseId, settings, compact: !mode.UsesDuration());
            var pending = exercise.Sets.FirstOrDefault(item => item.Status == "Pending");
            var previousWeight = exercise.Sets.Where(item => item.Status == "Completed").MaxBy(item => item.SetNumber)?.ActualWeightKg;
            var draft = freestyle ? setDrafts.GetValueOrDefault((exercise.Id, pending?.Id)) : null;
            var setRest = !freestyle || restingExercise == exercise.Id ? rest : null;
            var skip = WorkoutActionStyles.Skip(() => ChangeAsync($"{path}/skip"));
            skip.Text = "Skip";
            skip.FontSize = 13;
            var fields = new LoggedSetFields(pending?.ActualReps, pending?.ActualWeightKg ?? previousWeight,
                pending?.ActualDurationSeconds, settings, mode, showTimers: true, rest: setRest,
                exerciseClock: clock, showDistance: showDistance, savedDistance: pending?.ActualDistanceMeters,
                previous: previous, draft: draft, savedRpe: pending?.Rpe, savedNotes: pending?.Notes, secondaryAction: skip);
            if (freestyle)
                focusedFields = (exercise.Id, pending?.Id, fields);
            var validation = Text("");
            var setNumber = pending?.SetNumber ?? exercise.Sets.Count + 1;
            var setTitle = setNumber <= exercise.PlannedSets ? $"Set {setNumber} of {exercise.PlannedSets}" : $"Set {setNumber}";
            var entry = new VerticalStackLayout { Spacing = 6 };
            var setHeading = Heading(setTitle, 17);
            entry.Add(pending is null ? setHeading : WorkoutIcon.Header(setHeading,
                WorkoutIcon.Create("×", "Delete pending set", () => DeleteSetAsync(exercise.Id, pending.Id))));
            entry.Add(fields);
            entry.Add(validation);
            var canFinish = exercise.CompletedSets > 0 && exercise.PendingSets == 0;
            var target = exercise.PlannedSets;
            var progressView = ExerciseCardView.SetProgress(exercise.CompletedSets, target);
            body.Add(progressView);
            var reachedTarget = canFinish && exercise.CompletedSets >= target;
            entry.IsVisible = !reachedTarget;
            fields.SetTimingActive(!reachedTarget);
            entry.Add(fields.SetActions("Log set", () =>
            {
                if (!fields.TryRead(out var values))
                {
                    validation.Text = mode.ValidateSet(null, null, null) ?? "Check the set measurements.";
                    return Task.CompletedTask;
                }
                fields.StopTiming();
                return RecordSetAsync(exercise.Id, pending?.Id, values);
            }, showLabel: true));
            if (reachedTarget)
            {
                var completedTimer = clock is null ? null : new WorkoutElapsedControl("Exercise time", settings, exerciseClock: clock);
                if (completedTimer is not null) body.Add(completedTimer);
                var addSet = new Button { Text = "Add New Set", HorizontalOptions = LayoutOptions.Start, MinimumHeightRequest = 48 };
                addSet.Clicked += (_, _) =>
                {
                    addSet.IsVisible = false;
                    if (completedTimer is not null) completedTimer.IsVisible = false;
                    entry.IsVisible = true;
                    fields.SetTimingActive(true);
                };
                body.Add(addSet);
                body.Add(AppControls.Action("Skip exercise", () => ChangeAsync($"{path}/skip"), primary: false));
            }
            body.Add(new BoxView { HeightRequest = 1, BackgroundColor = Line, IsVisible = !reachedTarget });
            body.Add(entry);

        }
        else if (exercise.Status == "Pending" && exerciseRunning)
        {
            body.Add(WorkoutActionStyles.Skip(() => ChangeAsync($"{path}/skip")));
        }

        return TwoSidedExerciseCard(exercise, position, body, exercise.Status == "InProgress");
    }

    private Border SavedExerciseCard(WorkoutSessionExerciseResponse exercise, WorkoutSessionSetResponse[] sets)
    {
        var summary = new VerticalStackLayout { Spacing = 10 };
        summary.Add(new Border
        {
            StyleId = "ExerciseLogStatusChip", HorizontalOptions = LayoutOptions.Start,
            Padding = new Thickness(9, 4),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
            Content = new Label { Text = "Completed", FontSize = 13, FontAttributes = FontAttributes.Bold,
                StyleId = "ActiveExerciseStatus" }
        });

        var target = exercise.PlannedDurationSeconds is > 0
            ? settings.FormatTimer(exercise.PlannedDurationSeconds.Value)
            : $"{exercise.PlannedReps} reps";
        summary.Add(Text($"Target · {WorkoutHistoryPage.FormatSetCount(exercise.PlannedSets)} · {target}"));
        summary.Add(ExerciseFormGuide.GuideButton(this, api, exercise.ExerciseId, exercise.ExerciseName,
            exercise.ImageUrl, exercise.ExerciseInstructions, exercise.MuscleGroup));
        summary.Add(SavedExerciseSummary.Sets(sets, settings));
        return TwoSidedExerciseCard(exercise, exercise.ExerciseOrder, summary, active: false, dayStatus: "Completed");
    }

    private Border TwoSidedExerciseCard(WorkoutSessionExerciseResponse exercise, int position,
        VerticalStackLayout logging, bool active, string? dayStatus = null)
    {
        var progress = new ExerciseProgressSection(api, exercise.ExerciseId, settings, kinetic: true, showToggle: false,
            scope: new(AssignmentId: workout?.Session.MemberWorkoutPlanAssignmentId));
        var history = new VerticalStackLayout { Spacing = 8, IsVisible = false };
        var side = new Grid { Children = { logging, history } };
        bool changing = false;
        double scrollBeforeProgress = 0;
        var progressAction = new ContentView();
        var open = WorkoutActionStyles.Progress(() => ChangeSideAsync(true));
        open.Text = "Progress";
        open.FontSize = 13;
        SemanticProperties.SetDescription(open, $"View progress for {exercise.ExerciseName}");
        progressAction.Content = open;
        var heading = WorkoutIcon.Header(Heading(exercise.ExerciseName, 21), progressAction);
        var card = ExerciseCardView.Create(heading, side, position, active, dayStatus);

        var back = AppControls.Action("← Back to exercise", () => ChangeSideAsync(false), primary: false);
        history.Add(back);
        var sets = exercise.Sets.Where(item => item.Status == "Completed").ToArray();
        if (sets.Length > 0)
        {
            var dateLabel = workout?.Session.WorkoutDate == DateOnly.FromDateTime(DateTime.Today) ? "Today" : "This workout";
            history.Add(Heading(dateLabel, 16));
            foreach (var set in sets)
            {
                var values = new LoggedExerciseSet(set.ActualReps, set.ActualWeightKg, set.ActualDurationSeconds, set.ActualDistanceMeters);
                history.Add(Text($"Set {set.SetNumber} · {FormatSet(settings, values)}"));
            }
        }
        history.Add(Heading("Recent sessions", 16));
        history.Add(progress);

        return card;

        async Task ChangeSideAsync(bool showProgress)
        {
            if (changing || showProgress == history.IsVisible) return;
            changing = true;
            var scroll = (Content as Grid)?.Children.OfType<ScrollView>().FirstOrDefault();
            if (showProgress && scroll is not null) scrollBeforeProgress = scroll.ScrollY;
            var reducedMotion = ReduceExerciseCardMotion();
            try
            {
                if (reducedMotion)
                    await side.FadeToAsync(0, 75);
                else
                    await side.RotateYToAsync(showProgress ? 90 : -90, 110, Easing.CubicIn);

                progressAction.IsVisible = !showProgress;
                logging.IsVisible = !showProgress;
                history.IsVisible = showProgress;
                if (reducedMotion)
                    await side.FadeToAsync(1, 85);
                else
                {
                    side.RotationY = showProgress ? -90 : 90;
                    await side.RotateYToAsync(0, 130, Easing.CubicOut);
                }
                if (!showProgress && scroll is not null)
                    await scroll.ScrollToAsync(scroll.ScrollX, scrollBeforeProgress, animated: false);
            }
            finally
            {
                side.RotationY = 0;
                side.Opacity = 1;
                changing = false;
            }

            if (showProgress) await progress.ShowAsync();
        }
    }

    private static bool ReduceExerciseCardMotion()
    {
#if ANDROID
        return !global::Android.Animation.ValueAnimator.AreAnimatorsEnabled();
#elif IOS
        return UIKit.UIAccessibility.IsReduceMotionEnabled;
#else
        return true;
#endif
    }

    private void SaveFocusedDraft()
    {
        if (focusedFields is not { } editor) return;
        setDrafts[(editor.Exercise, editor.Set)] = editor.Fields.CaptureDraft();
        focusedFields = null;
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
        var choice = await AppControls.ChooseAsync(this, "Use synced workout", "Cancel", null, choices);
        var selected = Array.IndexOf(choices, choice);
        if (selected < 0) return;

        var updated = await api.PostAsync<WorkoutSessionDetailResponse>(path,
            new UseSyncedWorkoutRequest(candidates[selected].Id, Version));
        rest.Stop();
        Show(updated);
    }, "Could not apply the synced workout. Reload the plan and try again.");

    private string SessionPath => $"{MemberTrainingApi.SessionsPath}/{workout!.Session.Id}";
    private string Version => workout!.Session.RowVersion;

    private Task ChooseSubstitutionAsync(Guid exerciseId, Label feedback) => RunAsync(async () =>
    {
        feedback.Text = "Looking for substitutes…";
        feedback.IsVisible = true;
        try
        {
            var path = $"{SessionPath}/exercises/{exerciseId}/substitutions";
            var master = await api.GetAsync<WorkoutSubstitutionMaster>($"{path}?master=true");
            if (string.IsNullOrWhiteSpace(master.MovementPattern))
            {
                await AppControls.ShowNoticeAsync(this, "No compatible substitutes",
                    "This exercise does not have a movement pattern assigned in the catalog.");
                return;
            }

            string[]? equipment = [];
            if (master.Equipment.Count > 0)
                equipment = await AppControls.SelectMultipleAsync(this, "Available equipment",
                    master.Equipment.ToArray(), "Find substitutes");
            if (equipment is null) return;

            var query = string.Join("&", equipment.Select(item => $"equipment={Uri.EscapeDataString(item)}"));
            var choices = await api.GetAsync<List<GymExerciseOption>>(query.Length == 0 ? path : $"{path}?{query}");
            if (choices.Count == 0)
            {
                await AppControls.ShowNoticeAsync(this, "No compatible substitutes", master.Equipment.Count > 0
                    ? "No alternatives match the selected equipment. Try another selection."
                    : "No matching alternatives are available for this exercise.");
                return;
            }

            var labels = choices.Select(option => $"{option.Name} · {option.Equipment}").ToArray();
            var selected = await AppControls.SelectAsync(this, "Choose a substitute", labels,
                description: "This changes the exercise for this workout only.", applyLabel: "Replace exercise");
            if (selected is not int index) return;

            Show(await api.PostAsync<WorkoutSessionDetailResponse>(path,
                new ApplyWorkoutSubstitutionRequest(choices[index].Id, Version, equipment)));
        }
        catch (WorkoutRequestException error)
        {
            if (error.Message == "Review your movement restrictions before choosing a substitute.")
            {
                await AppControls.ShowNoticeAsync(this, "Review movement restrictions",
                    "RepPath can only suggest substitutes after you confirm you have no movement restrictions. " +
                    "Review the answer in Profile → Allergies and injuries. Choose None only if it applies to you.");
            }
            else
                await AppControls.ShowNoticeAsync(this, "Substitute unavailable", error.Message);
        }
        catch (HttpRequestException error) when (error.StatusCode != HttpStatusCode.Unauthorized)
        {
            await AppControls.ShowNoticeAsync(this, "Could not load substitutes", "Check your connection and try again.");
        }
        catch (OperationCanceledException)
        {
            await AppControls.ShowNoticeAsync(this, "Could not load substitutes", "The request timed out. Try again.");
        }
        finally
        {
            feedback.IsVisible = false;
        }
    }, "Could not substitute the exercise. Reload the workout and try again.");

    private async Task FinishAsync()
    {
        if (workout is not { } current) return;
        var count = WorkoutDayLogging.UnfinishedCount(current);
        if (count > 0 && !await DisplayAlertAsync("Finish workout?",
            WorkoutDayLogging.FinishMessage(count), "Finish workout", "Keep logging")) return;
        await ChangeAsync("complete", finishUnfinished: count > 0);
    }

    private Task ChangeAsync(string action, bool exitAfter = false, Guid? focusAfter = null, bool finishUnfinished = false) => RunAsync(async () =>
    {
        var updated = action == "complete"
            ? await api.CompleteWorkoutAsync(workout!.Session.Id, Version, finishUnfinished)
            : await api.PostAsync<WorkoutSessionDetailResponse>($"{SessionPath}/{action}",
                new WorkoutSessionConcurrencyRequest { RowVersion = Version });
        if (updated is null)
        {
            rest.Stop();
            Results.Children.Clear();
            Results.Add(Text("Workout completion is pending. RepPath will retry when the connection returns."));
            return;
        }

        if (focusAfter.HasValue) focusedExercise = focusAfter;
        Show(updated);
        if (action == "complete") await api.HealthWorkoutSync.ExportAfterCompletionAsync(updated.Session);
        if (exitAfter) await Navigation.PopAsync();
    }, "Could not update the workout. Reload it and try again.");

    private Task UpdateSetAsync(Guid exerciseId, WorkoutSessionSetResponse set, LoggedExerciseSet values) => RunAsync(async () =>
    {
        Show(await api.PutAsync<WorkoutSessionDetailResponse>($"{SessionPath}/exercises/{exerciseId}/sets/{set.Id}", new UpdateWorkoutSessionSetRequest
        {
            SetType = set.SetType, ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds,
            ActualDistanceMeters = values.DistanceMeters ?? set.ActualDistanceMeters, ActualRestSeconds = set.ActualRestSeconds, Rpe = values.Rpe,
            Notes = values.Notes, RowVersion = Version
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
        var draftKey = (exerciseId, pendingId);
        if (pendingId is null)
        {
            var updated = await api.PostAsync<WorkoutSessionDetailResponse>(setsPath, new AddWorkoutSessionSetRequest
            {
                ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds, ActualDistanceMeters = values.DistanceMeters, Rpe = values.Rpe, Notes = values.Notes,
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
                    ActualReps = values.Reps, ActualWeightKg = values.WeightKg, ActualDurationSeconds = values.DurationSeconds, ActualDistanceMeters = values.DistanceMeters, Rpe = values.Rpe, Notes = values.Notes,
                    RowVersion = Version
                });
            if (focusedFields is { } editor && editor.Exercise == exerciseId)
                focusedFields = null;
            setDrafts.Remove(draftKey);
            setDrafts.Remove((exerciseId, setId));
            WorkoutRestCountdown.ConfirmSet();
            restingExercise = exerciseId;
            var completedExercise = completed.Exercises.Single(item => item.Id == exerciseId);
            var summary = completed.Session.AllowFreestyle ? completedExercise.ExerciseName : "Set logged";
            rest.StartIfEnabled(completedExercise.PlannedRestSeconds, $"{summary} · {FormatSet(settings, values)}");
            Show(completed);
        }
    }, "Could not record the set. Reload the workout before retrying.");
}
