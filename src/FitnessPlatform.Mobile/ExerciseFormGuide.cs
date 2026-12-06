using FitnessPlatform.Contracts.Exercises;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseFormGuide : VerticalStackLayout
{
    public ExerciseFormGuide(ExerciseResponse exercise, Page page, ImageSource?[]? offlineMedia = null)
    {
        Spacing = 10;
        var positions = new List<View>();
        AddPosition(exercise.ImageUrl, "Start position", 0);
        AddPosition(exercise.EndImageUrl, "End position", 1);
        if (positions.Count > 0)
        {
            Add(MemberContentPage.Heading("How to perform"));
            Add(FilledControl.Columns(positions.ToArray()));
        }

        var gif = offlineMedia is null ? MemberPhotoPicker.PhotoSource(exercise.GifUrl) : offlineMedia.ElementAtOrDefault(2);
        if (gif is not null)
        {
            var animation = new Image { HeightRequest = 190, Aspect = Aspect.AspectFit, IsVisible = false };
            var play = new Button { Text = "Play demonstration" };
            play.Clicked += (_, _) =>
            {
                animation.IsVisible = !animation.IsVisible;
                animation.Source = animation.IsVisible ? gif : null;
                animation.IsAnimationPlaying = animation.IsVisible;
                play.Text = animation.IsVisible ? "Stop demonstration" : "Play demonstration";
            };
            Add(play);
            Add(animation);
            page.Disappearing += (_, _) =>
            {
                animation.IsAnimationPlaying = false;
                animation.IsVisible = false;
                animation.Source = null;
                play.Text = "Play demonstration";
            };
        }
        if (offlineMedia is null && Uri.TryCreate(exercise.VideoUrl, UriKind.Absolute, out var video) && video.Scheme == Uri.UriSchemeHttps)
            Add(MemberContentPage.TextAction("Open demonstration video", () => Browser.Default.OpenAsync(video)));

        var primary = ExerciseMuscleMap.Tags(string.IsNullOrWhiteSpace(exercise.PrimaryMuscles) ? exercise.MuscleGroup : exercise.PrimaryMuscles);
        var supporting = ExerciseMuscleMap.Tags(exercise.SecondaryMuscles);
        if (primary.Length > 0 || supporting.Length > 0)
        {
            Add(MemberContentPage.Heading("Muscles worked"));
            Add(FilledControl.Columns(Diagram("Front", ExerciseMuscleMap.Front), Diagram("Back", ExerciseMuscleMap.Back)));
            AddTags("Primary", primary, ExerciseMuscleMap.PrimaryColor);
            AddTags("Supporting", supporting, ExerciseMuscleMap.SupportingColor);
        }
        if (!string.IsNullOrWhiteSpace(exercise.Description))
        {
            Add(MemberContentPage.Heading("Description"));
            Add(MemberContentPage.Text(exercise.Description));
        }
        if (!string.IsNullOrWhiteSpace(exercise.Instructions))
        {
            Add(MemberContentPage.Heading("Instructions"));
            var instructions = System.Text.RegularExpressions.Regex.Replace(exercise.Instructions,
                @"</(?:li|p)>|<br\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            instructions = System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(instructions, "<[^>]*>", "")).Trim();
            Add(MemberContentPage.Text(instructions));
        }

        void AddPosition(string? photo, string caption, int index)
        {
            var source = offlineMedia is null ? MemberPhotoPicker.PhotoSource(photo) : offlineMedia.ElementAtOrDefault(index);
            if (source is null) return;
            var picture = new Image { Source = source, HeightRequest = 150, Aspect = Aspect.AspectFit };
            SemanticProperties.SetDescription(picture, $"{exercise.Name}, {caption.ToLowerInvariant()}");
            positions.Add(new VerticalStackLayout { Children = { picture, MemberContentPage.Text(caption) } });
        }

        View Diagram(string caption, IReadOnlyList<ExerciseMuscleMap.Region> regions)
        {
            var drawing = new GraphicsView { Drawable = new MuscleDrawing(regions, primary, supporting), HeightRequest = 140 };
            AutomationProperties.SetIsInAccessibleTree(drawing, false);
            return new VerticalStackLayout { Children = { drawing, new Label { Text = caption, HorizontalTextAlignment = TextAlignment.Center } } };
        }

        void AddTags(string caption, string[] tags, string accent)
        {
            if (tags.Length == 0) return;
            Add(new Label { Text = caption, TextColor = Color.FromArgb(accent), FontAttributes = FontAttributes.Bold });
            var chips = new FlexLayout { Wrap = FlexWrap.Wrap, Direction = FlexDirection.Row };
            foreach (var tag in tags)
                chips.Children.Add(new Border
                {
                    Padding = new Thickness(9, 4), Margin = new Thickness(0, 0, 5, 5),
                    BackgroundColor = KineticLogPage.Raised,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 13 },
                    Content = new Label { Text = tag, FontSize = 13 }
                });
            Add(chips);
        }
    }

    private sealed class MuscleDrawing(IReadOnlyList<ExerciseMuscleMap.Region> regions, string[] primary, string[] supporting) : IDrawable
    {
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
                canvas.FillColor = Color.FromArgb(ExerciseMuscleMap.ColorFor(part.Group, primary, supporting));
                var path = new PathF();
                path.MoveTo(part.Points[0].X, part.Points[0].Y);
                foreach (var point in part.Points.Skip(1))
                    path.LineTo(point.X, point.Y);
                path.Close();
                canvas.FillPath(path);
                canvas.DrawPath(path);
            }
        }
    }
}
