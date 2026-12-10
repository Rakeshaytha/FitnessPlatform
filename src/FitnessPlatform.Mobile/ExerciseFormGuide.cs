using System.Globalization;
using FitnessPlatform.Contracts.Exercises;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseFormGuide : VerticalStackLayout
{
    public ExerciseFormGuide(ExerciseResponse exercise, ImageSource?[]? offlineMedia = null, bool showName = true)
    {
        Spacing = 10;
        if (showName)
            Add(MemberContentPage.Heading(exercise.Name, 16));

        var instructions = System.Text.RegularExpressions.Regex.Replace(exercise.Instructions ?? "",
            @"</(?:li|p)>|<br\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        instructions = System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(instructions, "<[^>]*>", "")).Trim();
        if (string.IsNullOrWhiteSpace(instructions))
            instructions = exercise.Description;
        var instructionText = MemberContentPage.Text(string.IsNullOrWhiteSpace(instructions) ? "No instructions have been added." : instructions);

        var impact = new VerticalStackLayout { Spacing = 8 };
        var tagsColumn = new VerticalStackLayout { Spacing = 4 };
        var drawings = new List<(GraphicsView View, MuscleDrawing Drawing)>();
        var primary = ExerciseMuscleMap.Tags(string.IsNullOrWhiteSpace(exercise.PrimaryMuscles) ? exercise.MuscleGroup : exercise.PrimaryMuscles);
        var supporting = ExerciseMuscleMap.Tags(exercise.SecondaryMuscles);
        if (primary.Length > 0 || supporting.Length > 0)
        {
            var mapRow = new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions = { new(new GridLength(3, GridUnitType.Star)), new(new GridLength(2, GridUnitType.Star)) }
            };
            mapRow.Add(FilledControl.Columns(Diagram("Front", ExerciseMuscleMap.Front), Diagram("Back", ExerciseMuscleMap.Back)), 0);
            mapRow.Add(tagsColumn, 1);
            impact.Add(mapRow);
            AddTags("Primary", primary, ExerciseMuscleMap.PrimaryColor);
            AddTags("Supporting", supporting, ExerciseMuscleMap.SupportingColor);
        }
        else
            impact.Add(MemberContentPage.Text("Muscle impact data is unavailable for this exercise."));

        var scroller = new ExerciseMediaGallery(exercise, offlineMedia);
        var guide = new ContentView { Content = scroller.IsVisible ? scroller : MemberContentPage.Text("No visual guide has been added.") };
        SegmentedPills? tabs = null;
        tabs = new SegmentedPills(["Muscle Impact", "Exercise Guide"], index =>
        {
            Select(index);
            return Task.CompletedTask;
        });
        Add(tabs);
        Add(impact);
        Add(guide);
        Add(MemberContentPage.Heading("Instructions", 15));
        Add(instructionText);
        Select(0);
        Loaded += (_, _) =>
        {
            if (impact.IsVisible) AnimateImpact();
        };
        Unloaded += (_, _) => StopImpact();

        void Select(int index)
        {
            tabs?.Select(index);
            impact.IsVisible = index == 0;
            guide.IsVisible = index == 1;
            if (index == 0 && Handler is not null) AnimateImpact();
            else StopImpact();
        }

        void StopImpact() => this.AbortAnimation("MuscleImpact");

        void AnimateImpact()
        {
            if (drawings.Count == 0) return;
            StopImpact();
            new Animation(amount =>
            {
                foreach (var (view, drawing) in drawings)
                {
                    drawing.Intensity = (float)amount;
                    view.Invalidate();
                }
            }, 0.35, 1, Easing.CubicOut).Commit(this, "MuscleImpact", length: 650);
        }

        View Diagram(string caption, IReadOnlyList<ExerciseMuscleMap.Region> regions)
        {
            var model = new MuscleDrawing(regions, primary, supporting);
            var drawing = new GraphicsView { Drawable = model, HeightRequest = 110 };
            drawings.Add((drawing, model));
            AutomationProperties.SetIsInAccessibleTree(drawing, false);
            return new VerticalStackLayout { Children = { drawing, new Label { Text = caption, HorizontalTextAlignment = TextAlignment.Center } } };
        }

        void AddTags(string caption, string[] tags, string accent)
        {
            if (tags.Length == 0) return;
            tagsColumn.Add(new Label { Text = caption, TextColor = Color.FromArgb(accent), FontAttributes = FontAttributes.Bold });
            var chips = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row };
            foreach (var tag in tags)
                chips.Children.Add(new Border
                {
                    Padding = new Thickness(9, 4), Margin = new Thickness(0, 0, 5, 5),
                    BackgroundColor = KineticLogPage.Raised,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 13 },
                    Content = new Label { Text = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(tag.ToLowerInvariant()), FontSize = 12 }
                });
            tagsColumn.Add(chips);
        }
    }

    internal static Button GuideButton(Page owner, ExerciseResponse exercise) =>
        GuideButton(owner, exercise.Name, () => Task.FromResult(exercise));

    internal static Button GuideButton(Page owner, MemberTrainingApi api, Guid exerciseId, string name,
        string? fallbackPhoto = null, string? fallbackInstructions = null, string? fallbackMuscles = null)
    {
        ExerciseResponse? media = null;
        return GuideButton(owner, name, async () =>
        {
            media ??= await api.GetOptionalAsync<ExerciseResponse>($"api/exercise-library/{exerciseId}")
                ?? new ExerciseResponse
                {
                    Name = name, ImageUrl = fallbackPhoto, Instructions = fallbackInstructions ?? "",
                    MuscleGroup = fallbackMuscles ?? ""
                };
            return media;
        });
    }

    private static Button GuideButton(Page owner, string name, Func<Task<ExerciseResponse>> load)
    {
        var button = AppControls.Action("Guide & Muscles", async () =>
        {
            try
            {
                var guide = new ExerciseFormGuide(await load(), showName: false);
                await AppControls.ShowExerciseGuideAsync(owner, name, guide);
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or WorkoutRequestException)
            {
                await AppControls.ShowNoticeAsync(owner, "Exercise guide unavailable", "Try opening the guide again.");
            }
        }, primary: false);
        button.BackgroundColor = Color.FromArgb("#132831");
        button.BorderColor = Color.FromArgb("#387C99");
        button.TextColor = Color.FromArgb("#7DD3FC");
        button.CornerRadius = 20;
        button.MinimumHeightRequest = 44;
        button.FontSize = 13;
        button.HorizontalOptions = LayoutOptions.Start;
        return button;
    }
    internal sealed class MuscleDrawing(IReadOnlyList<ExerciseMuscleMap.Region> regions, string[] primary, string[] supporting) : IDrawable
    {
        public float Intensity { get; set; } = 1;

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var scale = Math.Min(dirtyRect.Width / 100, dirtyRect.Height / 145);
            if (scale <= 0) return;
            canvas.Translate((dirtyRect.Width - 100 * scale) / 2, 0);
            canvas.Scale(scale, scale);
            canvas.FillColor = Color.FromArgb(ExerciseMuscleMap.NeutralColor);
            canvas.FillEllipse(40, 5, 20, 22);
            canvas.StrokeColor = KineticLogPage.Canvas;
            canvas.StrokeSize = 2;
            foreach (var part in regions)
            {
                var highlight = ExerciseMuscleMap.ColorFor(part.Group, primary, supporting);
                var path = new PathF();
                path.MoveTo(part.Points[0].X, part.Points[0].Y);
                foreach (var point in part.Points.Skip(1))
                    path.LineTo(point.X, point.Y);
                path.Close();
                canvas.FillColor = Color.FromArgb(ExerciseMuscleMap.NeutralColor);
                canvas.FillPath(path);
                canvas.FillColor = Color.FromArgb(highlight).WithAlpha(Intensity);
                canvas.FillPath(path);
                canvas.DrawPath(path);
            }
        }
    }
}
