using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class AccountDeletionTrackingPage : MemberContentPage
{
    private readonly Entry reference = new() { Placeholder = "Request reference", MaxLength = 36 };

    public AccountDeletionTrackingPage() : base("Track account deletion")
    {
        Body.Add(reference);
        Body.Add(TextAction("Check status", CheckAsync));
        Body.Add(TextAction("Close", () => Navigation.PopModalAsync()));
        AddResults();
    }

    private Task CheckAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (!Guid.TryParse(reference.Text, out var id))
        {
            Results.Add(Text("Enter the request reference."));
            return;
        }

        using var response = await RepPathApi.Client.PostAsJsonAsync("api/privacy/deletion/status", new AccountDeletionLookup(id));
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            Results.Add(Text("Confirmed request unavailable."));
            return;
        }
        response.EnsureSuccessStatusCode();
        var status = await response.Content.ReadFromJsonAsync<AccountDeletionStatus>();
        Results.Add(Text(status?.Status ?? "Request status unavailable."));
    }, "Request status is temporarily unavailable.");
}
