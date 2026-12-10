namespace FitnessPlatform.Mobile;

internal static class MemberPager
{
    internal static View Create(int page, int totalPages, Func<int, Task> load, int? showing = null, int? records = null)
    {
        var previous = AppControls.Action("Previous", () => load(page - 1), primary: false);
        previous.IsEnabled = page > 1;
        var next = AppControls.Action("Next", () => load(page + 1), primary: showing.HasValue);
        next.IsEnabled = page < totalPages;
        var pager = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Star) }
        };
        var label = new Label
        {
            Text = $"Page {page} of {totalPages}", VerticalOptions = LayoutOptions.Center,
            TextColor = KineticLogPage.Muted, FontSize = 13
        };
        pager.Add(previous, 0);
        pager.Add(label, 1);
        pager.Add(next, 2);
        if (showing is not int count || records is not int total) return pager;
        label.Text += $" · Showing {count} of {total} plans";
        label.HorizontalTextAlignment = TextAlignment.Center;
        pager.Remove(label);
        pager.ColumnDefinitions.RemoveAt(1);
        Grid.SetColumn(next, 1);
        return new VerticalStackLayout { Spacing = 6, Children = { label, pager } };
    }

    internal static async Task ScrollToAsync(ContentPage owner, View results)
    {
        if (owner.Content is ScrollView scroll)
            await scroll.ScrollToAsync(results, ScrollToPosition.Start, animated: false);
    }
}
