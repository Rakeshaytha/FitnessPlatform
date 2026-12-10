using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FitnessPlatform.Contracts.Authentication;

namespace FitnessPlatform.Mobile;

internal static class GoogleMemberSignIn
{
    internal static async Task<LoginResponse> SignInAsync()
    {
        if (RepPathApi.Client.BaseAddress is null)
            throw new InvalidOperationException("A RepPath API address has not been configured for this build.");

        var verifier = Encode(RandomNumberGenerator.GetBytes(32));
        var challenge = Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var start = await PostAsync<GoogleStartResponse>("start", new GoogleStartRequest(OperatingSystem.IsIOS() ? "ios" : "android", challenge));
        if (!Uri.TryCreate(start.Url, UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps || url.Host != "accounts.google.com")
            throw new InvalidOperationException("Invalid Google sign-in address.");

        var result = await WebAuthenticator.Default.AuthenticateAsync(url, new Uri("reppath-auth://google"));
        if (!result.Properties.TryGetValue("googleCode", out var code) || string.IsNullOrWhiteSpace(code) ||
            !result.Properties.TryGetValue("googleState", out var state))
            throw new OperationCanceledException();
        return await PostAsync<LoginResponse>("exchange", new GoogleExchangeRequest(code, state, verifier));
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<T> PostAsync<T>(string route, object payload) where T : class
    {
        using var response = await RepPathApi.Client.PostAsJsonAsync($"api/auth/google/{route}", payload);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<WorkoutRequestError>();
            throw new InvalidOperationException(error?.Error ?? "Google sign-in could not be completed.");
        }
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Empty Google sign-in response.");
    }
}
