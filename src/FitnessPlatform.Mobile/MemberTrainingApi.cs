using System.Net;
using FitnessPlatform.Contracts.Profiles;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutPlans;

namespace FitnessPlatform.Mobile;

internal sealed class MemberTrainingApi(string accessToken)
{
    internal const string PlansPath = "api/member/workout-plans";
    internal const string SessionsPath = "api/member/workout-sessions";

    private MemberAppSettings? lastSettings;
    private MobileHealthWorkoutSync? healthWorkoutSync;
    internal MobileHealthWorkoutSync HealthWorkoutSync => healthWorkoutSync ??= new(this);

    public async Task<MemberAppSettings> ReadSettingsAsync()
    {
        try { return lastSettings = await GetAsync<MemberAppSettings>("api/member/settings"); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        { return lastSettings ?? new(); }
    }

    public async Task SaveSettingsAsync(MemberAppSettings value)
    {
        await PutAsync("api/member/settings", value);
        lastSettings = value;
    }

    public Task<List<MemberTrainingPlan>> ListAsync() => GetAsync<List<MemberTrainingPlan>>($"{PlansPath}/training");

    public Task<MemberWorkoutPlanDetailResponse> GetAsync(Guid assignmentId) =>
        GetAsync<MemberWorkoutPlanDetailResponse>($"{PlansPath}/training/{assignmentId}");


    public async Task<T> GetAsync<T>(string path) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Get, path));

    public async Task<T?> GetOptionalAsync<T>(string path) where T : class
    {
        var response = await SendAsync(HttpMethod.Get, path);
        if (response.StatusCode != HttpStatusCode.NoContent)
            return await ReadAsync<T>(response);

        response.Dispose();
        return null;
    }

    public async Task<T> PostAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Post, path, body));

    public async Task PostAsync(string path, object body)
    {
        using var response = await SendAsync(HttpMethod.Post, path, body);
    }

    public async Task<T> PatchAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Patch, path, body));

    public async Task<T> PutAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Put, path, body));

    public async Task<T> DeleteAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Delete, path, body));

    public async Task PutAsync(string path, object body)
    {
        using var response = await SendAsync(HttpMethod.Put, path, body);
    }

    public async Task DeleteAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Delete, path);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        using (response)
            return await response.Content.ReadFromJsonAsync<T>()
                ?? throw new System.Text.Json.JsonException("RepPath returned an empty response.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        var response = await RepPathApi.Client.SendAsync(request);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            if ((path.StartsWith(SessionsPath + "/", StringComparison.Ordinal) ||
                 path.StartsWith("api/member/trainer-plan-requests/", StringComparison.Ordinal)) &&
                response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable)
            {
                WorkoutRequestError? detail = null;
                try { detail = await response.Content.ReadFromJsonAsync<WorkoutRequestError>(); }
                catch (System.Text.Json.JsonException) { }
                if (!string.IsNullOrWhiteSpace(detail?.Error))
                    throw new WorkoutRequestException(detail.Error, response.StatusCode);
            }
            throw new HttpRequestException("RepPath could not complete the request.", null, response.StatusCode);
        }
    }
}

internal sealed record WorkoutRequestError(string? Error);

internal sealed class WorkoutRequestException(string message, HttpStatusCode status)
    : HttpRequestException(message, null, status);

internal static class RepPathApi
{
    public static HttpClient Client { get; } = new()
    {
        BaseAddress = ApiAddress(),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static Uri? ApiAddress()
    {
        var configured = typeof(RepPathApi).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "RepPathApiBaseUrl")?.Value;
        if (Uri.TryCreate(configured?.TrimEnd('/') + "/", UriKind.Absolute, out var address) &&
            address.Scheme == Uri.UriSchemeHttps)
            return address;
#if DEBUG && ANDROID
        return new Uri("http://127.0.0.1:5192/");
#else
        return null;
#endif
    }
}
