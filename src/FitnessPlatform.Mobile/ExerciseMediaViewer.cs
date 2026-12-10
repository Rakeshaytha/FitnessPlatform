namespace FitnessPlatform.Mobile;

internal sealed class ExerciseMediaViewer : ContentPage
{
    private readonly TaskCompletionSource<bool> closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Image picture;
    private bool closing;

    internal Task Closed => closed.Task;

    internal ExerciseMediaViewer(string name, string caption, ImageSource source, bool animated)
    {
        BackgroundColor = KineticLogPage.Canvas;
        var close = AppControls.Action("Close  ×", CloseAsync, primary: false);
        close.MinimumHeightRequest = 44;
        SemanticProperties.SetDescription(close, "Close full-screen exercise media");
        var title = new Label
        {
            Text = name, FontSize = 18, FontAttributes = FontAttributes.Bold,
            TextColor = KineticLogPage.Ink, VerticalOptions = LayoutOptions.Center
        };
        var header = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }
        };
        header.Add(title, 0);
        header.Add(close, 1);

        picture = new Image { Source = source, Aspect = Aspect.AspectFit, IsAnimationPlaying = animated };
        SemanticProperties.SetDescription(picture, $"{name}, {caption.ToLowerInvariant()}");
        var label = new Label { Text = caption, TextColor = KineticLogPage.Muted, HorizontalTextAlignment = TextAlignment.Center };
        var layout = new Grid
        {
            Padding = new Thickness(16, 12, 16, 16), RowSpacing = 10,
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
        };
        layout.Add(header, 0, 0);
        layout.Add(picture, 0, 1);
        layout.Add(label, 0, 2);
        Content = layout;
    }

    protected override bool OnBackButtonPressed()
    {
        _ = CloseAsync();
        return true;
    }

    protected override void OnDisappearing()
    {
        if (closing)
        {
            picture.IsAnimationPlaying = false;
            picture.Source = null;
        }
        base.OnDisappearing();
    }

    private async Task CloseAsync()
    {
        if (closing) return;
        closing = true;
        try
        {
            await Navigation.PopModalAsync();
            closed.TrySetResult(true);
        }
        finally { closing = false; }
    }
}
