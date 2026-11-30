using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Api.Endpoints;

internal static class NearbyGymEndpoints
{
    public static void MapNearbyGyms(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/member/gyms").RequireAuthorization(policy => policy.RequireRole("Member"));
        group.MapPost("/search", SearchAsync);
        group.MapPut("/preferred", SaveAsync);
    }

    private static Guid UserId(HttpContext http) =>
        Guid.TryParse(http.User.FindFirstValue("sub"), out var id) ? id : Guid.Empty;

    private static async Task<IResult> SearchAsync(GymSearchRequest input, HttpContext http, FitnessPlatformDbContext db,
        IHttpClientFactory clients, IConfiguration config, CancellationToken ct)
    {
        var user = UserId(http);
        if (user == Guid.Empty) return Results.Unauthorized();
        if (!await db.WorkoutPreferences.AnyAsync(pref => pref.TrainingLocation == "Gym" &&
            db.UserProfiles.Any(profile => profile.Id == pref.UserProfileId && profile.UserId == user), ct))
        {
            return Results.BadRequest(new { Error = "Select Gym in your workout preferences to search nearby." });
        }

        var address = input.Address?.Trim();
        var hasAddress = address is { Length: > 0 and <= 250 };
        var hasCoordinates = input.Latitude is >= -90 and <= 90 && input.Longitude is >= -180 and <= 180;
        if (!hasAddress && !hasCoordinates)
            return Results.BadRequest(new { Error = "Enter a city, neighborhood, or address, or use your location." });

        var key = config["GooglePlaces:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
            return Results.Json(new { Error = "Nearby gym search is not configured. You can enter your gym name below." }, statusCode: 503);

        var body = new JsonObject
        {
            ["textQuery"] = hasAddress ? $"gyms near {address}" : "gyms",
            ["includedType"] = "gym",
            ["strictTypeFiltering"] = true,
            ["pageSize"] = 8
        };
        if (!hasAddress)
        {
            body["locationBias"] = new JsonObject
            {
                ["circle"] = new JsonObject
                {
                    ["center"] = new JsonObject { ["latitude"] = input.Latitude, ["longitude"] = input.Longitude },
                    ["radius"] = 5000
                }
            };
            body["rankPreference"] = "DISTANCE";
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("X-Goog-Api-Key", key);
        request.Headers.Add("X-Goog-FieldMask", "places.displayName,places.formattedAddress,places.googleMapsUri");
        try
        {
            using var response = await clients.CreateClient("GooglePlaces").SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                var data = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
                var gyms = (data?["places"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
                    .Select(place => new NearbyGym(
                        place["displayName"]?["text"]?.GetValue<string>() ?? "",
                        place["formattedAddress"]?.GetValue<string>(),
                        place["googleMapsUri"]?.GetValue<string>()))
                    .Where(gym => gym.Name.Length > 0).ToList();
                return Results.Ok(gyms);
            }
        }
        catch (HttpRequestException) { }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }

        return Results.Json(new { Error = "Gym search is temporarily unavailable. You can enter your gym name below." }, statusCode: 503);
    }

    private static async Task<IResult> SaveAsync(SaveGymRequest input, HttpContext http,
        FitnessPlatformDbContext db, CancellationToken ct)
    {
        var user = UserId(http);
        if (user == Guid.Empty) return Results.Unauthorized();
        var name = input.Name?.Trim();
        if (name?.Length > 150) return Results.BadRequest(new { Error = "Gym names are limited to 150 characters." });
        var profile = await db.UserProfiles.SingleOrDefaultAsync(item => item.UserId == user, ct);
        if (profile is null) return Results.NotFound();
        profile.PreferredGymName = string.IsNullOrEmpty(name) ? null : name;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
