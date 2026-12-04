using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.WorkoutSessions;
using Microsoft.AspNetCore.DataProtection;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;

namespace FitnessPlatform.Api.Endpoints;

internal static class WhoopWorkoutImportEndpoints
{
    private const string AuthorizeUrl = "https://api.prod.whoop.com/oauth/oauth2/auth";
    private const string TokenUrl = "https://api.prod.whoop.com/oauth/oauth2/token";
    private const string WorkoutsUrl = "https://api.prod.whoop.com/developer/v2/activity/workout";

    internal static void MapWhoopWorkoutImport(this RouteGroupBuilder group)
    {
        group.MapPost("/whoop/mobile/start", Start);
        group.MapPost("/whoop/mobile/import", CompleteAsync);
        group.MapPost("/whoop/mobile/sync", SyncAsync);
        group.MapGet("/whoop/mobile/callback", Callback).AllowAnonymous();
    }

    private static IResult Start(ClaimsPrincipal principal, IConfiguration config, IDataProtectionProvider protection)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var id)) return Results.Unauthorized();
        if (Settings.Read(config) is not { } settings)
            return Results.Json(new { Error = "WHOOP is not configured on this RepPath server." }, statusCode: 503);
        var nonce = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
        var state = Protector(protection).Protect($"{id:D}|{nonce}", TimeSpan.FromMinutes(10));
        var url = QueryHelpers.AddQueryString(AuthorizeUrl, new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = settings.ClientId, ["redirect_uri"] = settings.Redirect,
            ["scope"] = "read:workout offline", ["state"] = state
        });
        return Results.Ok(new WhoopImportStart(url, state));
    }

    private static async Task<IResult> CompleteAsync(WhoopImportComplete request, ClaimsPrincipal principal,
        IConfiguration config, IDataProtectionProvider protection, IHttpClientFactory clients,
        IWorkoutSessionChangeStore store, FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var id)) return Results.Unauthorized();
        if (Settings.Read(config) is not { } settings) return Results.StatusCode(503);
        if (!ValidState(request, id, protection)) return Results.BadRequest(new { Error = "Start a new WHOOP import." });

        using var http = clients.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(15);
        try
        {
            using var body = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["code"] = request.Code, ["redirect_uri"] = settings.Redirect,
                ["client_id"] = settings.ClientId, ["client_secret"] = settings.Secret
            });
            using var exchange = await http.PostAsync(TokenUrl, body, ct);
            if (!exchange.IsSuccessStatusCode ||
                await exchange.Content.ReadFromJsonAsync<TokenResponse>(ct) is not { AccessToken.Length: > 0 } token)
                return Results.BadRequest(new { Error = "WHOOP did not authorize the import. Try connecting again." });

            if (string.IsNullOrWhiteSpace(token.RefreshToken))
                return Results.BadRequest(new { Error = "WHOOP did not grant automatic sync permission. Reconnect your account." });
            return await ImportConnectedAsync(http, token, id, protection, store, db, clock, ct);
        }
        catch (Exception error) when (SqlConcurrencyExceptionHelper.IsConcurrencyConflict(error))
        {
            return Results.Conflict(new { Error = "Another workout import is running. Please try again." });
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException ||
            (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Results.Json(new { Error = "WHOOP could not be reached. Try again later." }, statusCode: 503);
        }
    }

    private static IResult Callback(string? code, string? state, HttpContext http, IDataProtectionProvider protection)
    {
        if (string.IsNullOrWhiteSpace(state) || state.Length > 2048) return Results.BadRequest();
        try { Protector(protection).Unprotect(state); }
        catch (Exception exception) when (exception is CryptographicException or FormatException) { return Results.BadRequest(); }

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        return Results.Redirect(QueryHelpers.AddQueryString("reppath-auth://google", new Dictionary<string, string?>
        {
            ["whoopCode"] = code is { Length: <= 2048 } ? code : "",
            ["whoopState"] = state
        }));
    }

    private static async Task<IResult> SyncAsync(SyncWhoopWorkouts request, ClaimsPrincipal principal, IConfiguration config,
        IDataProtectionProvider protection, IHttpClientFactory clients, IWorkoutSessionChangeStore store,
        FitnessPlatformDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var id)) return Results.Unauthorized();
        if (Settings.Read(config) is not { } settings) return Results.StatusCode(503);
        if (request.Connection is not { Length: > 0 and <= 8192 }) return Results.BadRequest();
        string refresh;
        var connectionProtector = ConnectionProtector(protection, id);
        try { refresh = connectionProtector.Unprotect(request.Connection); }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        { return Results.Ok(new WhoopMobileImportResult(null, null, "Reconnect WHOOP to resume automatic sync.")); }

        try
        {
            using var http = clients.CreateClient();
            http.Timeout = TimeSpan.FromSeconds(15);
            using var body = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["scope"] = "offline",
                ["client_id"] = settings.ClientId, ["client_secret"] = settings.Secret
            });
            using var response = await http.PostAsync(TokenUrl, body, ct);
            if (response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized)
                return Results.Ok(new WhoopMobileImportResult(null, null, "Reconnect WHOOP to resume automatic sync."));
            if (!response.IsSuccessStatusCode ||
                await response.Content.ReadFromJsonAsync<TokenResponse>(ct) is not { AccessToken.Length: > 0 } token)
                return Results.StatusCode(503);
            return await ImportConnectedAsync(http, token with { RefreshToken = token.RefreshToken ?? refresh }, id,
                protection, store, db, clock, ct);
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException ||
            (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Results.StatusCode(503);
        }
    }

    private static async Task<IResult> ImportConnectedAsync(HttpClient http, TokenResponse token, Guid id,
        IDataProtectionProvider protection, IWorkoutSessionChangeStore store, FitnessPlatformDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        var connection = ConnectionProtector(protection, id).Protect(token.RefreshToken!);
        try
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            var workouts = await ReadWorkoutsAsync(http, clock.GetUtcNow(), ct);
            if (workouts.Count == 0) return Results.Ok(new WhoopMobileImportResult(connection, new(0, 0)));
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var result = await new HealthWorkoutImport(store, clock)
                .ImportAsync(id, new ImportHealthWorkoutsRequest(workouts), ct, HealthWorkoutImport.Whoop);
            if (result.Value is not HealthWorkoutImportResult imported || result.Status != WorkoutSessionChangeStatus.Ok)
                return Results.Ok(new WhoopMobileImportResult(connection, null, "Workout import could not be completed. Try again."));
            await transaction.CommitAsync(ct);
            return Results.Ok(new WhoopMobileImportResult(connection, imported));
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException ||
            (error is OperationCanceledException && !ct.IsCancellationRequested) ||
            SqlConcurrencyExceptionHelper.IsConcurrencyConflict(error))
        {
            return Results.Ok(new WhoopMobileImportResult(connection, null, "Connected to WHOOP. Workouts could not be imported yet."));
        }
    }

    private static IDataProtector ConnectionProtector(IDataProtectionProvider protection, Guid memberId) =>
        protection.CreateProtector("RepPath.WhoopMobileConnection.v1", memberId.ToString("D"));

    private static async Task<List<ImportHealthWorkout>> ReadWorkoutsAsync(HttpClient http, DateTimeOffset now, CancellationToken ct)
    {
        var query = new Dictionary<string, string?>
        {
            ["start"] = now.AddDays(-7).ToString("O", CultureInfo.InvariantCulture),
            ["end"] = now.ToString("O", CultureInfo.InvariantCulture), ["limit"] = "25"
        };
        var workouts = new List<ImportHealthWorkout>();
        for (var page = 0; page < 4; page++)
        {
            var url = QueryHelpers.AddQueryString(WorkoutsUrl, query);
            var response = await http.GetFromJsonAsync<WorkoutPage>(url, ct);
            if (response is null) break;
            foreach (var item in response.Records)
            {
                var activity = item.Sport?.ToLowerInvariant() switch
                {
                    "running" or "treadmill" => "Running",
                    "walking" => "Walking",
                    "cycling" or "spinning" or "indoor cycling" => "Cycling",
                    "elliptical" => "Elliptical",
                    "rowing" => "Rowing",
                    "swimming" => "Swimming",
                    _ => null
                };
                if (activity is null || (item.End - item.Start).TotalSeconds is < 1 or > 86400 || item.End > now)
                    continue;

                var offset = item.Offset is { Length: 6 } value && (value[0] is '+' or '-') &&
                    TimeSpan.TryParseExact(value[1..], @"hh\:mm", CultureInfo.InvariantCulture, out var parsed) &&
                    parsed <= TimeSpan.FromHours(14)
                        ? (value[0] == '-' ? -parsed : parsed)
                        : item.Start.Offset;
                workouts.Add(new ImportHealthWorkout(activity, item.Start.ToOffset(offset), item.End.ToOffset(offset), item.Id?.ToString("D"),
                    item.Score?.Distance is >= 0 and <= 500000 ? item.Score.Distance : null));
            }
            if (string.IsNullOrEmpty(response.NextToken)) break;
            query["nextToken"] = response.NextToken;
        }
        return workouts;
    }

    private static bool ValidState(WhoopImportComplete request, Guid userId, IDataProtectionProvider protection)
    {
        if (request.Code is not { Length: > 0 and <= 2048 } || request.State is not { Length: > 0 and <= 2048 }) return false;
        try { return Protector(protection).Unprotect(request.State).StartsWith($"{userId:D}|", StringComparison.Ordinal); }
        catch (Exception error) when (error is CryptographicException or FormatException) { return false; }
    }

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider provider) =>
        provider.CreateProtector("RepPath.WhoopImport.v1").ToTimeLimitedDataProtector();

    private sealed record Settings(string ClientId, string Secret, string Redirect)
    {
        internal static Settings? Read(IConfiguration config) =>
            config["Whoop:ClientId"] is { Length: > 0 } id && config["Whoop:ClientSecret"] is { Length: > 0 } secret &&
            Uri.TryCreate(config["Whoop:MobileRedirectUri"], UriKind.Absolute, out var redirect) &&
            (redirect.Scheme == "https" || (redirect.IsLoopback && redirect.Scheme == "http")) &&
            string.IsNullOrEmpty(redirect.Query) && string.IsNullOrEmpty(redirect.Fragment)
                ? new(id, secret, redirect.AbsoluteUri) : null;
    }

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken);
    private sealed record WorkoutPage(List<WorkoutItem> Records, [property: JsonPropertyName("next_token")] string? NextToken);
    private sealed record WorkoutItem([property: JsonPropertyName("sport_name")] string? Sport, DateTimeOffset Start, DateTimeOffset End,
        [property: JsonPropertyName("timezone_offset")] string? Offset, Guid? Id, WorkoutScore? Score);
    private sealed record WorkoutScore([property: JsonPropertyName("distance_meter")] decimal? Distance);
}
