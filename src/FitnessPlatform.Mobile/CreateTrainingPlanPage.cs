using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class CreateTrainingPlanPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry name = new() { Placeholder = "Plan name", MaxLength = 200 };
    private readonly Entry weeks = new() { Text = "4", Keyboard = Keyboard.Numeric };
    private readonly VerticalStackLayout editor = new() { Spacing = 12 };
    private readonly VerticalStackLayout dayViews = new() { Spacing = 12 };
    private readonly List<DayEditor> days = [];
    private Guid? createdPlanId;
    private readonly Picker location = new() { Title = "Training location", ItemsSource = new[] { "Use my preference", "Gym", "Home", "Mixed" }, SelectedIndex = 0 };

    public CreateTrainingPlanPage(MemberTrainingApi api, MemberPlanOption? template = null,
        IReadOnlyList<WorkoutPlanDayDetailResponse>? templateDays = null) : base("Create workout plan")
    {
        this.api = api;
        editor.Add(Text("Plan name"));
        editor.Add(name);
        editor.Add(Text("Duration (weeks)"));
        editor.Add(weeks);
        editor.Add(Text("Training location"));
        editor.Add(location);
        editor.Add(dayViews);
        editor.Add(Action("Add training day", () => { AddDay(); return Task.CompletedTask; }));
        Body.Add(editor);
        Body.Add(Action("Save workout plan", SaveAsync));
        AddResults();
        if (template is not null)
        {
            name.Text = template.Name.Length > 190 ? template.Name[..190] + " (copy)" : template.Name + " (copy)";
            weeks.Text = template.DurationWeeks.ToString();
            if (location.Items.Contains(template.TrainingLocation))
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

        var day = new DayEditor(api, days.Count + 1, Navigation, source);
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
                new CreateWorkoutPlanRequest { Name = name.Text.Trim(), DurationWeeks = duration, Days = schedule,
                    TrainingLocation = location.SelectedIndex > 0 ? (string)location.SelectedItem : "" });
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
        private readonly VerticalStackLayout exercisesView = new() { Spacing = 8 };
        private readonly List<ExerciseEditor> exercises = [];
        private readonly int number;
        public View View { get; }

        private readonly WorkoutPlanDayDetailResponse? source;

        public DayEditor(MemberTrainingApi api, int number, INavigation navigation, WorkoutPlanDayDetailResponse? source)
        {
            this.number = number;
            this.source = source;
            name = new Entry { Text = source?.Name ?? $"Training day {number}", MaxLength = 150 };
            if (source?.IsRestDay == true)
            {
                View = Card(Heading($"Day {number} · Rest day"), name);
                return;
            }
            if (source?.Exercises.Count > 0)
            {
                foreach (var item in source.Exercises.OrderBy(item => item.ExerciseOrder))
                    AddExercise(item);
            }
            else
                AddExercise();

            View = Card(Heading($"Day {number}"), name, exercisesView,
                Action("Add exercise", () => { AddExercise(); return Task.CompletedTask; }));

            void AddExercise(WorkoutPlanExerciseDetailResponse? item = null)
            {
                if (exercises.Count >= 50)
                    return;
                var exercise = new ExerciseEditor(api, navigation, item);
                Border? row = null;
                row = Card(WorkoutIcon.Header(Text("Exercise target"), WorkoutIcon.Create("×", "Remove exercise", () =>
                {
                    if (exercises.Count > 1)
                    {
                        exercises.Remove(exercise);
                        exercisesView.Remove(row!);
                    }
                    return Task.CompletedTask;
                })), exercise.View);
                exercises.Add(exercise);
                exercisesView.Add(row);
            }
        }

        public CreateWorkoutPlanDayRequest? Read()
        {
            if (string.IsNullOrWhiteSpace(name.Text))
                return null;
            if (source?.IsRestDay == true)
                return new CreateWorkoutPlanDayRequest { DayNumber = number, Name = name.Text.Trim(), IsRestDay = true, Description = source.Description };
            var targets = new List<AddWorkoutPlanExerciseRequest>();
            foreach (var exercise in exercises)
            {
                var target = exercise.Read(targets.Count + 1);
                if (target is null || targets.Any(existing => existing.ExerciseId == target.ExerciseId))
                    return null;
                targets.Add(target);
            }
            return new CreateWorkoutPlanDayRequest { DayNumber = number, Name = name.Text.Trim(), Exercises = targets,
                Description = source?.Description ?? "", EstimatedDurationMinutes = source?.EstimatedDurationMinutes };
        }
    }

    private sealed class ExerciseEditor
    {
        private ExerciseResponse? selected;
        private int restSeconds;
        private string notes = "";
        private readonly Entry sets = new() { Text = "3", Keyboard = Keyboard.Numeric };
        private readonly Entry reps = new() { Text = "10", Keyboard = Keyboard.Numeric };
        private readonly Entry seconds = new() { Placeholder = "Optional", Keyboard = Keyboard.Numeric };
        public View View { get; }

        public ExerciseEditor(MemberTrainingApi api, INavigation navigation, WorkoutPlanExerciseDetailResponse? source)
        {
            if (source is not null)
            {
                selected = new ExerciseResponse { Id = source.ExerciseId, Name = source.ExerciseName };
                sets.Text = source.Sets.ToString();
                reps.Text = source.Reps.ToString();
                seconds.Text = source.DurationSeconds?.ToString();
                restSeconds = source.RestSeconds;
                notes = source.Notes;
            }
            var name = Heading(selected?.Name ?? "Choose an exercise", 16);
            var open = WorkoutIcon.Create("+", "Find exercise", () => navigation.PushAsync(new ExerciseLibraryPage(api, choice =>
            {
                selected = choice;
                name.Text = choice.Name;
            })));
            View = new VerticalStackLayout
            {
                Spacing = 5,
                Children = { WorkoutIcon.Header(name, open), Text("Sets"), sets, Text("Reps"), reps, Text("Duration (seconds)"), seconds }
            };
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
                if (!int.TryParse(seconds.Text, out var parsed) || parsed is < 1 or > 14400)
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
