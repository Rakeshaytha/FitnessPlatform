using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace FitnessPlatform.Web.Components.Pages;

public abstract class AdminPanel : ComponentBase
{
    [Inject(Key = "admin")]
    private MemberWorkoutApi Api { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    protected bool Busy { get; private set; }
    protected string? Error { get; private set; }
    protected string? Notice { get; set; }

    protected async Task<T?> GetAsync<T>(string path, bool allowMissing = false) where T : class
    {
        try
        {
            return await Api.SendAsync<T>(HttpMethod.Get, path, allowMissing: allowMissing);
        }
        catch (TaskCanceledException problem) when (problem.InnerException is TimeoutException)
        {
            return await Api.SendAsync<T>(HttpMethod.Get, path, allowMissing: allowMissing);
        }
    }

    protected Task<T?> SendAsync<T>(HttpMethod method, string path, object? body = null) where T : class =>
        Api.SendAsync<T>(method, path, body);

    protected Task SendAsync(HttpMethod method, string path, object? body = null) =>
        SendAsync<JsonNode>(method, path, body);

    protected async Task RunAsync(Func<Task> action)
    {
        if (Busy) return;
        Busy = true;
        Error = Notice = null;

        try { await action(); }
        catch (WorkoutApiException problem) when (problem.Status == HttpStatusCode.Unauthorized)
        {
            await Api.SignOutAsync();
            Navigation.NavigateTo("admin", forceLoad: true, replace: true);
        }
        catch (WorkoutApiException problem) { Error = problem.Message; }
        catch (TaskCanceledException problem) when (problem.InnerException is TimeoutException)
        {
            Error = "The administration server took too long to respond. Try again.";
        }
        catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException or JSException or System.Text.Json.JsonException)
        {
            Error = "The request could not be completed. Try again.";
        }
        finally { Busy = false; }
    }

    protected static string SearchQuery(string? search) =>
        string.IsNullOrWhiteSpace(search) ? "" : "&search=" + Uri.EscapeDataString(search.Trim());
}
