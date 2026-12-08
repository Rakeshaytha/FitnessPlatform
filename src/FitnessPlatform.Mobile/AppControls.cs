using System.Collections;
using System.Collections.Specialized;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using static FitnessPlatform.Mobile.KineticLogPage;

namespace FitnessPlatform.Mobile;

internal static class AppControls
{
    private static readonly Color Navy = Color.FromArgb("#111827");

    public static Button Action(string label, Func<Task> action, bool primary = true)
    {
        var button = new Button();
        StyleButton(button, label, primary);
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await action(); }
            finally { button.IsEnabled = true; }
        };
        return button;
    }

    public static void StyleButton(Button button, string label, bool primary = true)
    {
        button.StyleId = "AppButton";
        button.Text = label;
        button.BackgroundColor = primary ? Lime : Navy;
        button.TextColor = primary ? Canvas : Ink;
        button.BorderColor = Line;
        button.BorderWidth = primary ? 0 : 1;
        button.CornerRadius = 12;
        button.Padding = new Thickness(12, 6);
        button.MinimumHeightRequest = 48;
        button.FontSize = 16;
        button.FontAttributes = FontAttributes.Bold;
    }

    public static void StyleTile(Button tile, string label, bool selected)
    {
        StyleButton(tile, label, selected);
        SemanticProperties.SetDescription(tile, selected ? $"{label}, selected" : label);
    }

    public static Button Chip(string label, Func<Task> remove)
    {
        var chip = Action($"{label}  ×", remove, primary: false);
        chip.CornerRadius = 22;
        chip.FontSize = 14;
        SemanticProperties.SetDescription(chip, $"Remove {label} filter");
        return chip;
    }

    public static async Task<int?> SelectAsync(Page owner, string title, IReadOnlyList<string> labels, int selected = -1)
    {
        var draft = selected;
        var choices = new VerticalStackLayout { Spacing = 8 };
        var search = new SearchBar { Placeholder = "Search options", TextColor = Ink, PlaceholderColor = Muted,
            IsVisible = labels.Count > 10 };
        var apply = new Button();
        StyleButton(apply, "Apply");
        apply.IsEnabled = draft >= 0;
        void Render()
        {
            choices.Clear();
            for (var index = 0; index < labels.Count; index++)
            {
                var option = index;
                var label = labels[option];
                if (!label.Contains(search.Text ?? "", StringComparison.CurrentCultureIgnoreCase)) continue;
                var tile = new Button();
                StyleTile(tile, label, option == draft);
                tile.Clicked += (_, _) =>
                {
                    draft = option;
                    apply.IsEnabled = true;
                    foreach (var item in choices.Children.OfType<Button>())
                        StyleTile(item, item.Text, item == tile);
                };
                choices.Add(tile);
            }
        }

        search.TextChanged += (_, _) => Render();
        Render();
        var content = new VerticalStackLayout { Spacing = 8, Children = { search, choices } };
        return await ShowPanelAsync(owner, title, content, apply) ? draft : null;
    }

    public static async Task<string[]?> SelectMultipleAsync(Page owner, string title, IReadOnlyList<string> options,
        string applyLabel = "Apply")
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var choices = new VerticalStackLayout { Spacing = 8 };
        var search = new SearchBar { Placeholder = "Search options", TextColor = Ink, PlaceholderColor = Muted,
            IsVisible = options.Count > 10 };
        void Render()
        {
            choices.Clear();
            foreach (var option in options)
            {
                if (!option.Contains(search.Text ?? "", StringComparison.CurrentCultureIgnoreCase)) continue;
                var tile = new Button();
                StyleTile(tile, option, selected.Contains(option));
                tile.Clicked += (_, _) =>
                {
                    if (!selected.Add(option)) selected.Remove(option);
                    StyleTile(tile, option, selected.Contains(option));
                };
                choices.Add(tile);
            }
        }
        search.TextChanged += (_, _) => Render();
        Render();
        var apply = new Button();
        StyleButton(apply, applyLabel);
        var reset = Action("Reset", () =>
        {
            selected.Clear();
            Render();
            return Task.CompletedTask;
        }, primary: false);
        var content = new VerticalStackLayout { Spacing = 8, Children = { search, choices } };
        return await ShowPanelAsync(owner, title, content, apply, reset) ? selected.ToArray() : null;
    }

    public static async Task<string?> ChooseAsync(Page owner, string title, string cancel, string? destructive, params string[] choices)
    {
        var options = destructive is null ? choices : choices.Append(destructive).ToArray();
        var selected = await SelectAsync(owner, title, options);
        return selected is int index ? options[index] : cancel;
    }

    private static readonly HashSet<Page> PanelOwners = [];

    public static bool HasOpenPanel(Page page) => PanelOwners.Contains(page);

    public static async Task<bool> ShowPanelAsync(Page owner, string title, View body, Button apply, Button? reset = null)
    {
        var page = new SelectionPage(title, body, apply, reset);
        PanelOwners.Add(owner);
        try
        {
            await owner.Navigation.PushModalAsync(page);
            return await page.Result;
        }
        finally { PanelOwners.Remove(owner); }
    }

    private sealed class SelectionPage : ContentPage
    {
        private readonly TaskCompletionSource<bool> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool closing;
        public Task<bool> Result => result.Task;

        public SelectionPage(string title, View body, Button apply, Button? reset)
        {
#if IOS
            Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SetModalPresentationStyle(this,
                Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle.OverFullScreen);
#endif
            BackgroundColor = Color.FromArgb("#99070B12");
            var cancel = Action("Cancel", () => CloseAsync(false), primary: false);
            apply.Clicked += async (_, _) => await CloseAsync(true);
            var actions = new Grid { ColumnSpacing = 8 };
            if (reset is not null)
            {
                actions.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                actions.Add(reset, 0);
            }
            actions.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            actions.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            actions.Add(cancel, actions.ColumnDefinitions.Count - 2);
            actions.Add(apply, actions.ColumnDefinitions.Count - 1);
            var heading = MemberContentPage.Heading(title, 22);
            heading.TextColor = Ink;
            var panel = new Grid
            {
                RowSpacing = 12,
                RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
            };
            panel.Add(heading, 0, 0);
            panel.Add(new ScrollView { Content = body }, 0, 1);
            panel.Add(actions, 0, 2);
            var frame = new Border
            {
                BackgroundColor = Navy, Stroke = new SolidColorBrush(Line), Padding = 16,
                StrokeShape = new RoundRectangle { CornerRadius = 20 }, Content = panel
            };
            Content = new Grid { Children = { frame } };
            SizeChanged += (_, _) =>
            {
                if (Width <= 0 || Height <= 0) return;
                var wide = Width >= 640;
                frame.HorizontalOptions = wide ? LayoutOptions.Center : LayoutOptions.Fill;
                frame.VerticalOptions = wide ? LayoutOptions.Center : LayoutOptions.End;
                frame.WidthRequest = wide ? Math.Min(540, Width - 48) : -1;
                frame.HeightRequest = Math.Min(Height * .85, 640);
            };
        }

        protected override bool OnBackButtonPressed()
        {
            _ = CloseAsync(false);
            return true;
        }

        private async Task CloseAsync(bool applied)
        {
            if (closing) return;
            closing = true;
            await Navigation.PopModalAsync();
            result.TrySetResult(applied);
        }
    }
}

internal sealed class AppSelectionField : ContentView
{
    private readonly Button button = new();
    private IList? itemsSource;
    private int selectedIndex = -1;
    private string title = "Choose an option";
    private bool opening;

    public AppSelectionField()
    {
        AppControls.StyleButton(button, title, primary: false);
        button.Clicked += async (_, _) => await OpenAsync();
        Content = button;
    }

    public string Title
    {
        get => title;
        set { title = value; Refresh(); }
    }

    public IList? ItemsSource
    {
        get => itemsSource;
        set
        {
            var selected = SelectedItem;
            if (itemsSource is INotifyCollectionChanged previous) previous.CollectionChanged -= ItemsChanged;
            itemsSource = value;
            if (itemsSource is INotifyCollectionChanged current) current.CollectionChanged += ItemsChanged;
            SelectedItem = selected;
            Refresh();
        }
    }

    public BindingBase? ItemDisplayBinding { get; init; }
    public event EventHandler? SelectedIndexChanged;

    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            var next = value >= 0 && value < ItemsSource?.Count ? value : -1;
            if (next == selectedIndex) return;
            selectedIndex = next;
            Refresh();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem
    {
        get => selectedIndex >= 0 && selectedIndex < ItemsSource?.Count ? ItemsSource[selectedIndex] : null;
        set => SelectedIndex = value is null ? -1 : ItemsSource?.IndexOf(value) ?? -1;
    }

    private void ItemsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        SelectedIndex = selectedIndex;
        Refresh();
    }

    private string Display(object? item)
    {
        if (ItemDisplayBinding is Binding { Path: { } path } && item is not null)
            return item.GetType().GetProperty(path)?.GetValue(item)?.ToString() ?? "";
        return item?.ToString() ?? "";
    }

    private void Refresh()
    {
        var label = SelectedItem is { } item ? Display(item) : Title;
        button.Text = $"{label}  ▾";
        SemanticProperties.SetDescription(button, label == Title ? Title : $"{Title}, {label}");
    }

    private async Task OpenAsync()
    {
        if (opening || ItemsSource is not { Count: > 0 } options) return;
        var owner = Navigation.ModalStack.LastOrDefault() ?? GetOwner();
        if (owner is null) return;
        opening = true;
        try
        {
            var labels = options.Cast<object?>().Select(Display).ToArray();
            var choice = await AppControls.SelectAsync(owner, Title, labels, SelectedIndex);
            if (choice is int index && ReferenceEquals(options, ItemsSource))
                SelectedIndex = index;
        }
        finally { opening = false; }
    }

    private Page? GetOwner()
    {
        for (var element = Parent; element is not null; element = element.Parent)
            if (element is Page page) return page;
        return null;
    }
}


internal sealed class AppDateField : ContentView
{
    private readonly Button button;
    private DateTime? date;
    private string title = "Choose a date";

    public AppDateField()
    {
        button = AppControls.Action(title, OpenAsync, primary: false);
        Content = button;
    }

    public DateTime? Date
    {
        get => date;
        set
        {
            if (date == value) return;
            date = value;
            Refresh();
            DateSelected?.Invoke(this, EventArgs.Empty);
        }
    }

    public string Title
    {
        get => title;
        init { title = value; Refresh(); }
    }

    public DateTime MinimumDate { get; init; } = DateTime.MinValue;
    public DateTime MaximumDate { get; init; } = DateTime.MaxValue;
    public event EventHandler? DateSelected;

    private void Refresh()
    {
        button.Text = Date is DateTime value ? value.ToString("d MMM yyyy") : Title;
        SemanticProperties.SetDescription(button, Date is null ? Title : $"{Title}, {button.Text}");
    }

    private async Task OpenAsync()
    {
        Page? owner = null;
        for (var element = Parent; element is not null; element = element.Parent)
        {
            if (element is not Page page) continue;
            owner = page;
            break;
        }
        if (owner is null) return;

        var draft = Date;
        var anchor = Date ?? DateTime.Today;
        if (anchor < MinimumDate) anchor = MinimumDate;
        if (anchor > MaximumDate) anchor = MaximumDate;
        var month = new DateTime(anchor.Year, anchor.Month, 1);
        var calendar = new Grid { ColumnSpacing = 2, RowSpacing = 3 };
        for (var column = 0; column < 7; column++)
            calendar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var row = 0; row < 7; row++)
            calendar.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var caption = new Label { TextColor = Ink, VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center, FontAttributes = FontAttributes.Bold };
        var previous = new Button();
        AppControls.StyleButton(previous, "‹", primary: false);
        var next = new Button();
        AppControls.StyleButton(next, "›", primary: false);
        SemanticProperties.SetDescription(previous, "Previous month");
        SemanticProperties.SetDescription(next, "Next month");
        var navigation = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        navigation.Add(previous, 0);
        navigation.Add(caption, 1);
        navigation.Add(next, 2);
        var apply = new Button();
        AppControls.StyleButton(apply, "Apply");

        previous.Clicked += (_, _) => Move(-1);
        next.Clicked += (_, _) => Move(1);

        void Move(int offset)
        {
            month = month.AddMonths(offset);
            Render();
        }

        void Render()
        {
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            var firstDay = (int)culture.DateTimeFormat.FirstDayOfWeek;
            var offset = ((int)month.DayOfWeek - firstDay + 7) % 7;
            calendar.Clear();
            caption.Text = month.ToString("Y", culture);
            previous.IsVisible = month > new DateTime(MinimumDate.Year, MinimumDate.Month, 1);
            next.IsVisible = month < new DateTime(MaximumDate.Year, MaximumDate.Month, 1);
            apply.IsEnabled = draft.HasValue;
            for (var column = 0; column < 7; column++)
                calendar.Add(new Label { Text = culture.DateTimeFormat.GetShortestDayName((DayOfWeek)((firstDay + column) % 7)),
                    TextColor = Muted, HorizontalTextAlignment = TextAlignment.Center }, column, 0);
            var count = DateTime.DaysInMonth(month.Year, month.Month);
            for (var day = 1; day <= count; day++)
            {
                var candidate = month.AddDays(day - 1);
                var tile = new Button { IsEnabled = candidate >= MinimumDate.Date && candidate <= MaximumDate.Date };
                AppControls.StyleTile(tile, day.ToString(culture), draft == candidate);
                tile.MinimumWidthRequest = 0;
                tile.Padding = 1;
                tile.FontSize = 14;
                SemanticProperties.SetDescription(tile, draft == candidate ? $"{candidate:D}, selected" : $"{candidate:D}");
                tile.Clicked += (_, _) => { draft = candidate; Render(); };
                var position = offset + day - 1;
                calendar.Add(tile, position % 7, position / 7 + 1);
            }
        }

        Render();
        var content = new VerticalStackLayout { Spacing = 8, Children = { navigation, calendar } };
        if (await AppControls.ShowPanelAsync(owner, Title, content, apply))
            Date = draft;
    }
}
