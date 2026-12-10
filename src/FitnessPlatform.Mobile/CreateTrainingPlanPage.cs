using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class CreateTrainingPlanPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly MemberAppSettings settings;
    private readonly Entry name = new() { Placeholder = "Plan name", MaxLength = 200 };
    private readonly MemberPhotoPicker cover = new("Cover photo");
    private readonly Entry weeks = new() { Text = "4", Keyboard = Keyboard.Numeric };
    private readonly VerticalStackLayout editor = new() { Spacing = 12 };
    private readonly VerticalStackLayout dayViews = new() { Spacing = 12 };
    private readonly List<DayEditor> days = [];
    private Guid? createdPlanId;
    private readonly AppSelectionField location = new() { Title = "Training location", ItemsSource = new[] { "Use my preference", "Gym", "Home", "Mixed" }, SelectedIndex = 0 };

    public CreateTrainingPlanPage(MemberTrainingApi api, MemberAppSettings settings, MemberPlanOption? template = null,
        IReadOnlyList<WorkoutPlanDayDetailResponse>? templateDays = null) : base("Create workout plan")
    {
        this.api = api;
        this.settings = settings;
        Body.Children.RemoveAt(0);
        editor.Add(FilledControl.Field("Plan name", name));
        editor.Add(FilledControl.Columns(FilledControl.Field("Duration (weeks)", weeks),
            FilledControl.Field("Training location", location)));
        editor.Add(cover);
        editor.Add(dayViews);
        var addDay = TextAction("+ Add training day", () => { AddDay(); return Task.CompletedTask; });
        addDay.BackgroundColor = Colors.Transparent;
        addDay.TextColor = KineticLogPage.Lime;
        addDay.BorderColor = KineticLogPage.Lime;
        addDay.BorderWidth = 1;
        addDay.CornerRadius = 18;
        editor.Add(addDay);
        Body.Add(editor);
        var save = TextAction("Save Plan", SaveAsync);
        save.MinimumHeightRequest = 52;
        save.CornerRadius = 26;
        Body.Add(save);
        AddResults();
        if (template is not null)
        {
            name.Text = template.Name.Length > 190 ? template.Name[..190] + " (copy)" : template.Name + " (copy)";
            weeks.Text = template.DurationWeeks.ToString();
            cover.Value = template.CoverPhoto;
            if (location.ItemsSource?.Contains(template.TrainingLocation) == true)
                location.SelectedItem = template.TrainingLocation;
        }
        if (templateDays is { Count: > 0 })
        {
            foreach (var day in templateDays.OrderBy(item => item.DayNumber))
                AddDay(day);
        }
        else
            AddDay();
    }

    private void AddDay(WorkoutPlanDayDetailResponse? source = null)
    {
        if (days.Count >= 7)
            return;

        var day = new DayEditor(api, settings, days.Count + 1, this, source);
        days.Add(day);
        dayViews.Add(day.View);
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (createdPlanId is null)
        {
            if (string.IsNullOrWhiteSpace(name.Text) || !int.TryParse(weeks.Text, out var duration) || duration is < 1 or > 52)
            {
                Results.Add(Text("Enter a plan name and a duration between 1 and 52 weeks."));
                return;
            }

            var schedule = new List<CreateWorkoutPlanDayRequest>();
            foreach (var day in days)
            {
                var request = day.Read();
                if (request is null)
                {
                    Results.Add(Text("Name each day, add at least one exercise, and check its set and rep targets."));
                    return;
                }
                schedule.Add(request);
            }

            var created = await api.PostAsync<CreatedPlan>($"{MemberTrainingApi.PlansPath}/custom",
                new CreateWorkoutPlanRequest { Name = name.Text.Trim(), DurationWeeks = duration, Days = schedule, CoverPhoto = cover.Value,
                    TrainingLocation = location.SelectedIndex > 0 ? location.SelectedItem as string ?? "Use my preference" : "" });
            createdPlanId = created.Id;
            editor.IsEnabled = false;
        }

        await api.PostAsync($"{MemberTrainingApi.PlansPath}/{createdPlanId}/select",
            new SelectMemberPlanRequest(DateOnly.FromDateTime(DateTime.Today)));
        await Navigation.PopToRootAsync();
    }, "Could not save your workout plan. Check your setup and try again.");

    private sealed record CreatedPlan(Guid Id);

    private sealed class DayEditor
    {
        private readonly Entry name;
        private readonly AppSelectionField loggingMode = new() { Title = "Logging mode", ItemsSource = new[] { "In order", "Freestyle" } };
        private readonly VerticalStackLayout exercisesView = new() { Spacing = 8 };
        private readonly List<ExerciseEditor> exercises = [];
        private readonly int number;
        public View View { get; }

        private readonly WorkoutPlanDayDetailResponse? source;

        public DayEditor(MemberTrainingApi api, MemberAppSettings settings, int number, CreateTrainingPlanPage page, WorkoutPlanDayDetailResponse? source)
        {
            this.number = number;
            this.source = source;
            name = new Entry { Text = source?.Name ?? $"Training day {number}", MaxLength = 150 };
            if (source?.IsRestDay == true)
            {
                View = Card(Heading($"Day {number} · Rest day"), name);
                return;
            }
            (ExerciseEditor Exercise, int Index)? removed = null;
            var undo = TextAction("Undo", () =>
            {
                if (removed is { } previous && exercises.Count < 50)
                {
                    var index = Math.Min(previous.Index, exercises.Count);
                    exercises.Insert(index, previous.Exercise);
                    exercisesView.Insert(index, previous.Exercise.View);
                    removed = null;
                }
                return Task.CompletedTask;
            });
            undo.BackgroundColor = Colors.Transparent;
            undo.TextColor = KineticLogPage.Lime;
            var notice = WorkoutIcon.Header(Text("Exercise removed"), undo);
            notice.IsVisible = false;
            undo.Clicked += (_, _) => notice.IsVisible = removed is not null;

            if (source?.Exercises.Count > 0)
            {
                foreach (var item in source.Exercises.OrderBy(item => item.ExerciseOrder))
                    AddExercise(item);
            }
            else
                AddExercise();

            var add = TextAction("+ Add exercise", () => { AddExercise(); return Task.CompletedTask; });
            add.BackgroundColor = Colors.Transparent;
            add.TextColor = KineticLogPage.Muted;
            add.HorizontalOptions = LayoutOptions.Start;
            loggingMode.SelectedIndex = source?.AllowFreestyle == true ? 1 : 0;
            View = Card(Heading($"Day {number}"), name, Text("Logging mode"), loggingMode, exercisesView, notice, add);

            void AddExercise(WorkoutPlanExerciseDetailResponse? item = null)
            {
                if (exercises.Count >= 50)
                    return;
                var exercise = new ExerciseEditor(api, settings, page.Navigation, item, RemoveAsync);
                exercises.Add(exercise);
                exercisesView.Add(exercise.View);
            }

            async Task RemoveAsync(ExerciseEditor exercise)
            {
                const string remove = "Remove exercise";
                if (await AppControls.ChooseAsync(page, "Exercise options", "Cancel", remove) != remove)
                    return;
                var index = exercises.IndexOf(exercise);
                if (index < 0) return;
                exercises.RemoveAt(index);
                exercisesView.RemoveAt(index);
                removed = (exercise, index);
                notice.IsVisible = true;
            }
        }

        public CreateWorkoutPlanDayRequest? Read()
        {
            if (string.IsNullOrWhiteSpace(name.Text))
                return null;
            if (source?.IsRestDay == true)
                return new CreateWorkoutPlanDayRequest { DayNumber = number, Name = name.Text.Trim(), IsRestDay = true, Description = source.Description };
            if (exercises.Count == 0) return null;
            var targets = new List<AddWorkoutPlanExerciseRequest>();
            foreach (var exercise in exercises)
            {
                var target = exercise.Read(targets.Count + 1);
                if (target is null || targets.Any(existing => existing.ExerciseId == target.ExerciseId))
                    return null;
                targets.Add(target);
            }
            return new CreateWorkoutPlanDayRequest { DayNumber = number, Name = name.Text.Trim(), Exercises = targets, AllowFreestyle = loggingMode.SelectedIndex == 1,
                Description = source?.Description ?? "", EstimatedDurationMinutes = source?.EstimatedDurationMinutes };
        }
    }

    private sealed class ExerciseEditor
    {
        private ExerciseResponse? selected;
        private readonly int restSeconds;
        private string notes = "";
        private readonly Entry sets = new() { Text = "3", Keyboard = Keyboard.Numeric };
        private readonly Entry reps = new() { Text = "10", Keyboard = Keyboard.Numeric };
        private readonly Entry seconds = new() { Placeholder = "Optional", Keyboard = Keyboard.Text };
        public View View { get; }

        public ExerciseEditor(MemberTrainingApi api, MemberAppSettings settings, INavigation navigation, WorkoutPlanExerciseDetailResponse? source, Func<ExerciseEditor, Task> remove)
        {
            restSeconds = source?.RestSeconds ?? settings.DefaultRestSeconds;
            if (source is not null)
            {
                selected = new ExerciseResponse { Id = source.ExerciseId, Name = source.ExerciseName };
                sets.Text = source.Sets.ToString();
                reps.Text = source.Reps.ToString();
                seconds.Text = source.DurationSeconds is int duration ? settings.FormatDurationInput(duration) : null;


                notes = source.Notes;
            }
            var selector = new Button
            {
                Text = $"{selected?.Name ?? "Choose exercise"}  ›",
                BackgroundColor = Colors.Transparent,
                TextColor = KineticLogPage.Ink,
                FontAttributes = FontAttributes.Bold,
                MinimumHeightRequest = 48,
                Padding = new Thickness(6, 0)
            };
            selector.Clicked += async (_, _) => await navigation.PushAsync(new ExerciseLibraryPage(api, choice =>
            {
                selected = choice;
                selector.Text = $"{choice.Name}  ›";
            }));
            var options = WorkoutIcon.Create("⋯", "Exercise options", () => remove(this));
            View = Card(WorkoutIcon.Header(selector, options),
                FilledControl.Columns(FilledControl.Field("Sets", sets), FilledControl.Field("Reps", reps),
                    FilledControl.Field($"Time ({settings.DurationInputUnit})", seconds)));
        }

        public AddWorkoutPlanExerciseRequest? Read(int order)
        {
            if (selected is not ExerciseResponse exercise
                || !int.TryParse(sets.Text, out var count) || count is < 1 or > 20
                || !int.TryParse(reps.Text, out var repetitions) || repetitions is < 0 or > 500)
                return null;

            int? duration = null;
            if (!string.IsNullOrWhiteSpace(seconds.Text))
            {
                if (!ExerciseLoggingDefaults.TryParseDuration(seconds.Text, out var parsed) || parsed is not (>= 1 and <= 14400))
                    return null;
                duration = parsed;
            }
            if (repetitions == 0 && duration is null)
                return null;
            return new AddWorkoutPlanExerciseRequest
            {
                ExerciseId = exercise.Id, ExerciseOrder = order, Sets = count, Reps = repetitions, DurationSeconds = duration,
                RestSeconds = restSeconds, Notes = notes
            };
        }
    }
}
