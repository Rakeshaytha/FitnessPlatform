namespace FitnessPlatform.Mobile;

internal static class FilterControls
{
    internal static Button Trigger(Func<Task> edit)
    {
        var button = AppControls.Action(AppLanguage.Text("Filters"), edit, primary: false);
        button.ImageSource = WorkoutIcon.Image("☷");
        button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 6);
        return button;
    }

    internal static ToolbarItem Toolbar(Func<Task> edit)
    {
        var item = new ToolbarItem { Text = AppLanguage.Text("Filters"), IconImageSource = WorkoutIcon.Image("☷", primary: true) };
        item.Clicked += async (_, _) => await edit();
        return item;
    }

    internal static Task<bool> ShowAsync(Page owner, string title, View fields, Button reset)
    {
        if (reset.Text == "Reset") reset.Text = AppLanguage.Text("Reset");
        var apply = new Button();
        AppControls.StyleButton(apply, AppLanguage.Text("Apply"));
        return AppControls.ShowPanelAsync(owner, title, fields, apply, reset, closeInHeader: true);
    }

    internal static View Field(string title, View control) => new VerticalStackLayout
    {
        Spacing = 6,
        Children = { new Label { Text = title, FontSize = 14, TextColor = KineticLogPage.Muted }, control }
    };

    internal static AppSelectionField Draft(AppSelectionField source) => new()
    {
        Title = source.Title, ItemsSource = source.ItemsSource, SelectedIndex = source.SelectedIndex
    };

    internal static View Segments(AppSelectionField selection, IReadOnlyList<string> labels)
    {
        var picker = new SegmentedPills(labels, index =>
        {
            selection.SelectedIndex = index;
            return Task.CompletedTask;
        });
        selection.SelectedIndexChanged += (_, _) => picker.Select(selection.SelectedIndex);
        picker.Select(selection.SelectedIndex);
        return picker;
    }

    internal static View ChoicePills(AppSelectionField selection, IReadOnlyList<string> labels, bool wrap)
    {
        Layout row = wrap
            ? new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap }
            : new HorizontalStackLayout { Spacing = 6 };
        var buttons = new Button[labels.Count];
        for (var index = 0; index < labels.Count; index++)
        {
            var option = index;
            var button = new Button();
            AppControls.StyleButton(button, labels[index], primary: false);
            button.FontSize = 13;
            button.CornerRadius = 12;
            button.MinimumHeightRequest = 44;
            button.MinimumWidthRequest = 44;
            button.Padding = new Thickness(10, 4);
            if (wrap) button.Margin = new Thickness(0, 0, 6, 6);
            button.Clicked += (_, _) => selection.SelectedIndex = option;
            buttons[index] = button;
            row.Children.Add(button);
        }

        void Refresh()
        {
            for (var index = 0; index < buttons.Length; index++)
                SegmentedPills.SetSelected(buttons[index], selection.SelectedIndex == index);
        }

        selection.SelectedIndexChanged += (_, _) => Refresh();
        Refresh();
        return wrap ? row : new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Default,
            Content = row
        };
    }

    internal static void ShowChips(FlexLayout row, params string?[] selections)
    {
        row.Children.Clear();
        foreach (var selection in selections)
        {
            if (string.IsNullOrWhiteSpace(selection)) continue;
            row.Children.Add(new Border
            {
                BackgroundColor = KineticLogPage.Raised,
                Stroke = new SolidColorBrush(KineticLogPage.Line),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(9, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Content = new Label { Text = selection, FontSize = 12, TextColor = KineticLogPage.Ink }
            });
        }
        row.IsVisible = row.Children.Count > 0;
    }

    internal static FlexLayout ChipRow() => new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, IsVisible = false };
}
