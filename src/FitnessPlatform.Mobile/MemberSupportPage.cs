using System.Net;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class MemberSupportPage : MemberContentPage
{
    private const string Path = "api/member/support";
    private readonly MemberTrainingApi api;
    private readonly AppSelectionField category = new() { Title = "Category", ItemsSource = MemberSupportCategories.All.ToArray(), SelectedIndex = 0 };
    private readonly Editor message = new() { Placeholder = "Tell us what happened", MaxLength = 2000 };

    private readonly Label validation = new() { IsVisible = false, TextColor = Color.FromArgb("#FCA5A5"), FontSize = 13 };

    internal MemberSupportPage(MemberTrainingApi api, bool feedback = false) : base(feedback ? "Feedback" : "Support")
    {
        this.api = api;
        if (feedback)
        {
            category.SelectedItem = "Feature suggestion";
            message.Placeholder = "Tell us how we can improve RepPath";
        }
        var description = FilledControl.Field(feedback ? "Your feedback" : "Describe the issue", message);
        message.MinimumHeightRequest = 104;
        message.TextChanged += (_, _) => { if (!string.IsNullOrWhiteSpace(message.Text)) validation.IsVisible = false; };
        Body.Add(Card(Heading(feedback ? "Send feedback" : "Contact support"), category, description, validation, TextAction(feedback ? "Send feedback" : "Send request", SubmitAsync)));
        Body.Children.RemoveAt(0);
        var refresh = new ToolbarItem
        {
            Text = "Refresh requests",
            IconImageSource = WorkoutIcon.Image("↻"),
            Order = ToolbarItemOrder.Primary
        };
        refresh.Clicked += async (_, _) => await RefreshAsync();
        ToolbarItems.Add(refresh);
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!AppControls.HasOpenPanel(this)) await RefreshAsync();
    }

    private Task RefreshAsync() => RunAsync(LoadAsync, "Could not load support requests.");

    private Task SubmitAsync() => RunAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(message.Text))
        {
            validation.Text = "Enter a message before sending.";
            validation.IsVisible = true;
            return;
        }

        var created = await api.PostAsync<MemberSupportRequest>(Path,
            new CreateSupportRequest(category.SelectedItem as string ?? "General", message.Text));
        message.Text = "";
        if (!string.IsNullOrWhiteSpace(created.UrgentGuidance))
            await DisplayAlertAsync("Safety guidance", created.UrgentGuidance, "OK");
        await LoadAsync();
    }, "Could not send the support request.");

    private async Task LoadAsync()
    {
        MemberSupportRequest[] requests;
        try
        {
            requests = await api.GetAsync<MemberSupportRequest[]>(Path);
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            Results.Children.Clear();
            Results.Add(Text("Support requests are unavailable on this server. Try refreshing after the server is updated."));
            return;
        }
        Results.Children.Clear();
        Results.Add(Heading("My requests"));
        if (requests.Length == 0) Results.Add(Text("No support requests yet."));
        foreach (var request in requests)
            Results.Add(RequestCard(request));
    }

    private static View RequestCard(MemberSupportRequest request)
    {
        var (fill, ink) = request.Status switch
        {
            "Resolved" => ("#173427", "#A5F3BE"),
            "In review" => ("#30291C", "#FDE68A"),
            _ => ("#152C3A", "#A5E5F7")
        };
        var status = new Border
        {
            StrokeThickness = 0, BackgroundColor = Color.FromArgb(fill),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(8, 4),
            Content = new Label { Text = request.Status, FontSize = 12, FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb(ink) }
        };
        var response = Card(Heading("Support reply", 14), Text(
            string.IsNullOrWhiteSpace(request.Reply) ? "Awaiting a reply." : request.Reply));
        response.BackgroundColor = KineticLogPage.Raised;
        response.StrokeThickness = 0;
        var date = new Label { Text = $"Submitted {request.CreatedAtUtc.ToLocalTime():d MMM yyyy}",
            FontSize = 12, TextColor = KineticLogPage.Muted };
        var reference = AppControls.Action($"Copy reference · {request.Reference.ToString("N")[..8].ToUpperInvariant()}", async () =>
        {
            await Clipboard.Default.SetTextAsync(request.Reference.ToString("D"));
        }, primary: false);
        reference.HorizontalOptions = LayoutOptions.Start;
        reference.FontSize = 13;
        return Card(WorkoutIcon.Header(Heading(request.Category, 17), status), date,
            Text(request.Message), response, reference);
    }
}
