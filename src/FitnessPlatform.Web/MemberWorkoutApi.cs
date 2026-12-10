using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace FitnessPlatform.Web;

internal sealed class MemberWorkoutApi(HttpClient http, ProtectedSessionStorage storage, string requiredRole = "Member", string storageKey = "fitness-member-login")
{
    private string? token;

    public bool IsSignedIn => token is not null;
    public event Action? SignInChanged;

    private void SetToken(string? value)
    {
        var wasSignedIn = IsSignedIn;
        token = value;
        if (wasSignedIn != IsSignedIn) SignInChanged?.Invoke();
    }

    public async Task<bool> RestoreAsync()
    {
        try
        {
            var saved = await storage.GetAsync<MemberLogin>(storageKey);
            if (saved.Success && saved.Value is { } login && login.ExpiresAtUtc > DateTime.UtcNow)
            {
                SetToken(login.AccessToken);
                return true;
            }
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            // A token protected with a previous server key can no longer be restored.
        }

        await SignOutAsync();
        return false;
    }

    public async Task SignInAsync(FitnessPlatform.Contracts.Authentication.LoginRequest login)
    {
        var result = await SendAsync<FitnessPlatform.Contracts.Authentication.LoginResponse>(
            HttpMethod.Post, "api/auth/login", login, authenticate: false);
        if (result is null || !result.Roles.Contains(requiredRole, StringComparer.Ordinal))
        {
            throw new WorkoutApiException(HttpStatusCode.Forbidden, null, requiredRole switch
            {
                "Admin" => "Sign in with an administrator account.",
                "PrivacyOfficer" => "Sign in with a privacy officer account.",
                _ => "Sign in with a member account."
            });
        }

        await storage.SetAsync(storageKey, new MemberLogin(result.AccessToken, result.ExpiresAtUtc));
        SetToken(result.AccessToken);
    }

    internal async Task<string> StartGoogleAsync(bool link)
    {
        var verifier = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var challenge = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)));
        var route = link ? "link" : "start";
        var result = await SendAsync<FitnessPlatform.Contracts.Authentication.GoogleStartResponse>(HttpMethod.Post,
            $"api/auth/google/{route}", new FitnessPlatform.Contracts.Authentication.GoogleStartRequest("web", challenge),
            authenticate: link);
        if (!Uri.TryCreate(result?.Url, UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps || url.Host != "accounts.google.com")
            throw new WorkoutApiException(HttpStatusCode.BadGateway, null, "Invalid Google sign-in address.");
        await storage.SetAsync(storageKey + "-google", verifier);
        return url.AbsoluteUri;
    }

    internal async Task CompleteGoogleAsync(string? code, string state)
    {
        var key = storageKey + "-google";
        var saved = await storage.GetAsync<string>(key);
        await storage.DeleteAsync(key);
        if (!saved.Success || string.IsNullOrWhiteSpace(saved.Value) || string.IsNullOrWhiteSpace(code))
            throw new WorkoutApiException(HttpStatusCode.BadRequest, null, "Google sign-in expired or was cancelled.");
        var login = await SendAsync<FitnessPlatform.Contracts.Authentication.LoginResponse>(HttpMethod.Post,
            "api/auth/google/exchange", new FitnessPlatform.Contracts.Authentication.GoogleExchangeRequest(code, state, saved.Value),
            authenticate: false);
        if (login is null || !login.Roles.Contains(requiredRole, StringComparer.Ordinal))
            throw new WorkoutApiException(HttpStatusCode.Forbidden, null, "Sign in with a member account.");
        await storage.SetAsync(storageKey, new MemberLogin(login.AccessToken, login.ExpiresAtUtc));
        SetToken(login.AccessToken);
    }

    public async Task SignOutAsync()
    {
        SetToken(null);
        await storage.DeleteAsync(storageKey);
    }

    public async Task<T?> SendAsync<T>(
        HttpMethod method, string path, object? body = null, bool allowMissing = false, bool authenticate = true)
        where T : class
    {
        using var request = new HttpRequestMessage(method, path);
        if (authenticate)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NoContent ||
            (allowMissing && response.StatusCode == HttpStatusCode.NotFound))
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            string? code = null;
            string? error = null;
            try
            {
                var details = await response.Content.ReadFromJsonAsync<ApiError>();
                code = details?.Code;
                error = details?.Error;
                if (error is null && details?.Errors is { Length: > 0 } validationErrors)
                {
                    error = string.Join(" ", validationErrors);
                }
            }
            catch (JsonException)
            {
                // Some API responses have no JSON error body.
            }
            catch (NotSupportedException)
            {
                // Keep the HTTP status available to the caller.
            }

            throw new WorkoutApiException(response.StatusCode, code,
                error ?? (path == "api/auth/login" ? "Sign-in failed." : "The request could not be completed."));
        }

        return await response.Content.ReadFromJsonAsync<T>();
    }

    private sealed record MemberLogin(string AccessToken, DateTime ExpiresAtUtc);
    private sealed record ApiError(string? Code, string? Error, string[]? Errors);
}

internal sealed class WorkoutApiException(HttpStatusCode status, string? code, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
    public string? Code { get; } = code;
}
