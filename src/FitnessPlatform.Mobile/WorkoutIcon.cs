namespace FitnessPlatform.Mobile;

internal static class WorkoutIcon
{
    public static void Apply(Button button, string glyph, string label, bool primary = true)
    {
        AppControls.StyleButton(button, label, primary);
        button.ImageSource = Image(glyph, primary);
        if (glyph != "→")
        {
            button.Text = null;
            button.HorizontalOptions = LayoutOptions.Start;
        }
        if (button.ImageSource is FontImageSource image)
            image.Color = Color.FromArgb("#0B0D10");
        button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 8);
        button.MinimumWidthRequest = button.MinimumHeightRequest = 48;
        SemanticProperties.SetDescription(button, label);
        ToolTipProperties.SetText(button, label);
        AddMotion(button, button);
    }

    public static string? ForAction(string caption)
    {
        if (caption.StartsWith("Save ", StringComparison.Ordinal) || caption.StartsWith("Finish ", StringComparison.Ordinal))
            return "→";
        if (caption.StartsWith("Reload", StringComparison.Ordinal) || caption.StartsWith("Refresh", StringComparison.Ordinal))
            return "↻";
        if (caption.StartsWith("Find ", StringComparison.Ordinal) || caption.StartsWith("Search ", StringComparison.Ordinal))
            return "⌕";
        if (caption.StartsWith("Add ", StringComparison.Ordinal) || caption == "Create account")
            return "+";
        if (caption.StartsWith("Start ", StringComparison.Ordinal) || caption == "Resume workout")
            return "▶";
        return caption switch
        {
            "Apply filter" or "Apply filters" => "☷",
            "Previous page" or "Back to exercises" or "Back to sign in" => "‹",
            "Next page" or "Skip exercise" => "›",
            "Pause workout" => "Ⅱ",
            "Cancel workout" => "×",
            "Try again" => "↻",
            "Choose gym" => "→",
            "Move workout" or "Load training days" or "View meal schedule" => "▦",
            "Send email" or "Request review" or "Request professional review" => "✉",
            "Preview plan" or "Open trainer profile" => "↗",
            "Gym equipment" or "My saved diet plans" => "▤",
            _ => null
        };
    }

    public static ImageSource Image(string glyph, bool primary = false) => new FontImageSource
    {
        Glyph = glyph, Size = 24, Color = primary ? Colors.White : Color.FromArgb("#F8FAFC")
    };

    public static ImageButton Create(string glyph, string label, Func<Task> action, bool primary = false)
    {
        var button = new ImageButton
        {
            Source = Image(glyph, primary),
            WidthRequest = 48, HeightRequest = 48, Padding = 11, CornerRadius = 12,
            BackgroundColor = primary ? Color.FromArgb("#C6F432") : Color.FromArgb("#1F2430")
        };
        if (primary && button.Source is FontImageSource image)
            image.Color = Color.FromArgb("#0B0D10");
        Describe(button, label);
        AddMotion(button, button);
        button.Clicked += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            try { await action(); }
            finally { button.IsEnabled = true; }
        };
        return button;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, object> Animated = new();

    internal static void AddMotion(View view, IButtonController button)
    {
        if (Animated.TryGetValue(view, out _)) return;
        Animated.Add(view, new object());
#if !ANDROID
        var pointer = new PointerGestureRecognizer();
        pointer.PointerEntered += (_, _) => view.Animate("icon-feedback", value => view.Scale = value, view.Scale, 1.08, length: 120);
        pointer.PointerExited += (_, _) => view.Animate("icon-feedback", value => view.Scale = value, view.Scale, 1, length: 120);
        view.GestureRecognizers.Add(pointer);
#endif
        if (button is Button textButton)
        {
            textButton.Pressed += (_, _) => view.Animate("icon-feedback", value => view.Opacity = value, view.Opacity, .75, length: 90);
            textButton.Released += (_, _) => view.Animate("icon-feedback", value => view.Opacity = value, view.Opacity, 1, length: 120);
        }
        else if (button is ImageButton imageButton)
        {
            imageButton.Pressed += (_, _) => view.Animate("icon-feedback", value => view.Opacity = value, view.Opacity, .75, length: 90);
            imageButton.Released += (_, _) => view.Animate("icon-feedback", value => view.Opacity = value, view.Opacity, 1, length: 120);
        }
    }

    public static void Describe(ImageButton button, string label)
    {
        SemanticProperties.SetDescription(button, label);
        ToolTipProperties.SetText(button, label);
    }

    public static Grid Header(View content, params View[] actions)
    {
        var controls = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
        foreach (var action in actions)
            controls.Add(action);
        var row = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        content.VerticalOptions = LayoutOptions.Center;
        row.Add(content, 0);
        row.Add(controls, 1);
        return row;
    }
}
