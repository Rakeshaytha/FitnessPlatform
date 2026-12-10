using FitnessPlatform.Contracts.Exercises;

namespace FitnessPlatform.Mobile;

internal sealed class ExerciseMediaGallery : VerticalStackLayout
{
    public ExerciseMediaGallery(ExerciseResponse exercise, ImageSource?[]? offlineMedia = null)
    {
        Spacing = 6;
        var items = new HorizontalStackLayout { Spacing = 10 };
        AddMedia(exercise.ImageUrl, "Start position", 0);
        AddMedia(exercise.EndImageUrl, "End position", 1);
        AddMedia(exercise.GifUrl, "Animation", 2);
        if (offlineMedia is null && MemberPhotoPicker.ResolveMediaUri(exercise.VideoUrl) is { } video)
            items.Add(Tile("Demonstration video", AppControls.Action("Open video",
                () => Browser.Default.OpenAsync(video), primary: false)));

        if (items.Children.Count == 0)
        {
            IsVisible = false;
            return;
        }

        Add(MemberContentPage.Heading("Exercise gallery", 16));
        if (items.Children.Count > 1)
            Add(new Label { Text = "Swipe to see more", FontSize = 12, TextColor = KineticLogPage.Muted });
        var scroller = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Default,
            Content = items
        };
        SemanticProperties.SetDescription(scroller, $"{exercise.Name} media gallery");
        Add(scroller);

        void AddMedia(string? reference, string caption, int index)
        {
            var source = offlineMedia is null ? MemberPhotoPicker.PhotoSource(reference) : offlineMedia.ElementAtOrDefault(index);
            if (source is null) return;
            if (index == 2)
            {
                items.Add(Tile(caption, AppControls.Action("Play full screen", OpenAsync, primary: false)));
            }
            else
            {
                var picture = new ImageButton
                {
                    Source = source, HeightRequest = 136, Aspect = Aspect.AspectFit,
                    Padding = 0, CornerRadius = 8, BackgroundColor = KineticLogPage.Surface
                };
                SemanticProperties.SetDescription(picture, $"Open {caption.ToLowerInvariant()} full screen");
                picture.Clicked += async (_, _) => await OpenAsync();
                items.Add(Tile(caption, picture));
            }

            async Task OpenAsync()
            {
                Element? parent = this;
                while (parent is not null && parent is not Page)
                    parent = parent.Parent;
                if (parent is Page owner)
                    await AppControls.ShowExerciseMediaAsync(owner, exercise.Name, caption, source, animated: index == 2);
            }
        }
    }

    private static Border Tile(string caption, View content)
    {
        var tile = MemberContentPage.Card(new Label
        {
            Text = caption, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = KineticLogPage.Ink
        }, content);
        tile.WidthRequest = 216;
        tile.VerticalOptions = LayoutOptions.Start;
        tile.Padding = 10;
        tile.BackgroundColor = KineticLogPage.Canvas;
        return tile;
    }
}
