using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FitnessPlatform.Contracts.Authentication;
using FitnessPlatform.Infrastructure.Identity;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace FitnessPlatform.Api.Endpoints;

internal static class GoogleLoginEndpoints
{
    internal const string RateLimitPolicy = "google-login";
    private const string Provider = "Google";
    private const string AndroidReturn = "reppath-auth://google";

    internal static void MapGoogleLogin(this RouteGroupBuilder group)
    {
        var google = group.MapGroup("/google").RequireRateLimiting(RateLimitPolicy);
        google.MapPost("/start", (GoogleStartRequest request, IConfiguration config, IDataProtectionProvider protection) =>
            Start(request, config, protection, null)).AllowAnonymous();
        google.MapPost("/link", (GoogleStartRequest request, ClaimsPrincipal user, IConfiguration config, IDataProtectionProvider protection) =>
            Guid.TryParse(user.FindFirstValue("sub"), out var id) ? Start(request, config, protection, id) : Results.Unauthorized())
            .RequireAuthorization(policy => policy.RequireRole("Member"));
        google.MapGet("/callback", Callback).AllowAnonymous();
        google.MapPost("/exchange", ExchangeAsync).AllowAnonymous();
    }

    private static IResult Start(GoogleStartRequest request, IConfiguration config, IDataProtectionProvider protection, Guid? memberId)
    {
        if (request.Client is not ("web" or "android" or "ios") || !ValidKey(request.Challenge))
            return Results.BadRequest();
        if (Settings.Read(config) is not { } settings)
            return Error(503, "Google sign-in has not been configured.");

        var state = Protector(protection).Protect(JsonSerializer.Serialize(new State(request.Client, request.Challenge,
            memberId, WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24)))), TimeSpan.FromMinutes(10));
        var url = QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth", new Dictionary<string, string?>
        {
            ["client_id"] = settings.ClientId, ["redirect_uri"] = settings.Callback,
            ["response_type"] = "code", ["scope"] = "openid email", ["state"] = state,
            ["code_challenge"] = request.Challenge, ["code_challenge_method"] = "S256", ["prompt"] = "select_account"
        });
        return Results.Ok(new GoogleStartResponse(url));
    }

    private static IResult Callback(string? state, string? code, HttpContext context, IConfiguration config, IDataProtectionProvider protection)
    {
        if (Settings.Read(config) is not { } settings || ReadState(state, protection) is not { } login)
            return Results.BadRequest("Google sign-in expired. Start again in RepPath.");

        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        return Results.Redirect(QueryHelpers.AddQueryString(login.Client is "android" or "ios" ? AndroidReturn : settings.WebReturn,
            new Dictionary<string, string?> { ["googleCode"] = code ?? "", ["googleState"] = state }));
    }

    private static async Task<IResult> ExchangeAsync(GoogleExchangeRequest request, IConfiguration config, IDataProtectionProvider protection,
        IHttpClientFactory clients, UserManager<ApplicationUser> users, FitnessPlatformDbContext db, CancellationToken ct)
    {
        if (Settings.Read(config) is not { } settings)
            return Error(503, "Google sign-in has not been configured.");
        if (!ValidKey(request.Verifier) || string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 2048 ||
            ReadState(request.State, protection) is not { } login ||
            WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(request.Verifier))) != login.Challenge)
            return Error(400, "Google sign-in expired or was cancelled. Start again in RepPath.");

        var google = clients.CreateClient();
        GoogleIdentity? identity;
        try
        {
            identity = await GetIdentityAsync(google, request, settings, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return Error(503, "Google sign-in is temporarily unavailable.");
        }
        if (identity is null)
            return Error(400, "Google could not verify this account. Start again in RepPath.");

        var user = await users.FindByLoginAsync(Provider, identity.Subject);
        if (login.MemberId is Guid memberId)
        {
            var member = await users.FindByIdAsync(memberId.ToString());
            if (member is null || !string.Equals(member.Email, identity.Email, StringComparison.OrdinalIgnoreCase) ||
                !await CanSignInAsync(users, member) || (user is not null && user.Id != member.Id))
                return Error(409, "Choose the Google account with the same email as your RepPath member account.");
            if (user is null && !(await users.AddLoginAsync(member, new UserLoginInfo(Provider, identity.Subject, Provider))).Succeeded)
                return Error(409, "This Google account could not be linked.");
            user = member;
        }
        else if (user is null)
        {
            if (await users.FindByEmailAsync(identity.Email) is not null)
                return Error(409, "Sign in with your password on RepPath web, then choose Link Google account.");
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = identity.Email, Email = identity.Email,
                EmailConfirmed = true, IsActive = true, CreatedAtUtc = DateTime.UtcNow
            };
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (!(await users.CreateAsync(user)).Succeeded ||
                !(await users.AddToRoleAsync(user, "Member")).Succeeded ||
                !(await users.AddLoginAsync(user, new UserLoginInfo(Provider, identity.Subject, Provider))).Succeeded)
                return Error(409, "This Google account could not be registered.");
            await transaction.CommitAsync(ct);
        }

        if (!await CanSignInAsync(users, user))
            return Error(403, "This RepPath member account cannot sign in.");
        return AuthEndpoints.IssueLogin(user, ["Member"], config);
    }

    private static async Task<GoogleIdentity?> GetIdentityAsync(HttpClient http, GoogleExchangeRequest request, Settings settings, CancellationToken ct)
    {
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = request.Code, ["client_id"] = settings.ClientId, ["client_secret"] = settings.Secret,
            ["redirect_uri"] = settings.Callback, ["grant_type"] = "authorization_code", ["code_verifier"] = request.Verifier
        });
        using var token = await http.PostAsync("https://oauth2.googleapis.com/token", body, ct);
        if (!token.IsSuccessStatusCode) return null;
        using var tokenJson = JsonDocument.Parse(await token.Content.ReadAsByteArrayAsync(ct));
        if (!tokenJson.RootElement.TryGetProperty("access_token", out var accessToken) ||
            accessToken.GetString() is not { Length: > 0 } bearer) return null;

        using var message = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v2/userinfo");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode) return null;
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var claims = json.RootElement;
        return claims.TryGetProperty("verified_email", out var verified) && verified.ValueKind == JsonValueKind.True &&
            claims.TryGetProperty("id", out var subject) && subject.GetString() is { Length: > 0 and <= 128 } id &&
            claims.TryGetProperty("email", out var email) && email.GetString() is { Length: > 0 and <= 256 } address
            ? new GoogleIdentity(id, address) : null;
    }

    private static async Task<bool> CanSignInAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
        user.IsActive && !await manager.IsLockedOutAsync(user) && await manager.IsInRoleAsync(user, "Member");

    private static bool ValidKey(string? value) => value is { Length: 43 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider protection) =>
        protection.CreateProtector("RepPath.GoogleLogin.v1").ToTimeLimitedDataProtector();

    private static State? ReadState(string? state, IDataProtectionProvider protection)
    {
        if (string.IsNullOrWhiteSpace(state) || state.Length > 2048) return null;
        try { return JsonSerializer.Deserialize<State>(Protector(protection).Unprotect(state)); }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException) { return null; }
    }

    private static IResult Error(int status, string message) => Results.Json(new { Error = message }, statusCode: status);

    private sealed record State(string Client, string Challenge, Guid? MemberId, string Nonce);
    private sealed record GoogleIdentity(string Subject, string Email);
    private sealed record Settings(string ClientId, string Secret, string Callback, string WebReturn)
    {
        internal static Settings? Read(IConfiguration config) =>
            config["GoogleLogin:ClientId"] is { Length: > 0 } id && config["GoogleLogin:ClientSecret"] is { Length: > 0 } secret &&
            IsAllowedUrl(config["GoogleLogin:CallbackUrl"], out var callback) &&
            IsAllowedUrl(config["GoogleLogin:WebReturnUrl"], out var web)
                ? new Settings(id, secret, callback, web) : null;

        private static bool IsAllowedUrl(string? value, out string url)
        {
            url = "";
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "https" && !(uri.IsLoopback && uri.Scheme == "http")))
                return false;
            url = uri.AbsoluteUri;
            return true;
        }
    }
}
