using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Authentication;

namespace FitnessPlatform.Mobile;

internal sealed class MemberAuthApi
{
    public async Task<LoginResponse> SignInAsync(string email, string password)
    {
        if (RepPathApi.Client.BaseAddress is null)
            throw new InvalidOperationException("A RepPath API address has not been configured for this build.");

        using var response = await RepPathApi.Client.PostAsJsonAsync("api/auth/login", new LoginRequest { Email = email, Password = password });
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("The email or password was not accepted.");

        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException("Sign in with a verified RepPath member account.");

        response.EnsureSuccessStatusCode();

        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        if (login is null || string.IsNullOrWhiteSpace(login.AccessToken) || login.ExpiresAtUtc <= DateTime.UtcNow)
            throw new InvalidOperationException("RepPath returned an invalid sign-in session.");
        if (!login.Roles.Contains("Member", StringComparer.Ordinal))
            throw new InvalidOperationException("Sign in with a RepPath member account.");

        return login;
    }
}
