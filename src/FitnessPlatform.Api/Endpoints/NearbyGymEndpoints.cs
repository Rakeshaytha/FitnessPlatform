using System.Net.Http.Json;
using System.Text.Json;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.Exercises;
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
        group.MapPut("/preferred", SaveAsync).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapGet("/equipment", GetEquipmentAsync);
        group.MapPut("/equipment", SaveEquipmentAsync).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapGet("/alternatives/{exerciseId:guid}", GetAlternativesAsync);
    }

    private static Guid UserId(HttpContext http) =>
        Guid.TryParse(http.User.FindFirstValue("sub"), out var id) ? id : Guid.Empty;

    private static async Task<IResult> SearchAsync(GymSearchRequest input, HttpContext http,
        IHttpClientFactory clients, IConfiguration config, CancellationToken ct)
    {
        var user = UserId(http);
        if (user == Guid.Empty) return Results.Unauthorized();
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
        name = string.IsNullOrEmpty(name) ? null : name;
        if (!string.Equals(profile.PreferredGymName, name, StringComparison.OrdinalIgnoreCase))
            profile.PreferredGymEquipment = null;
        profile.PreferredGymName = name;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static Task<FitnessPlatform.Domain.Entities.UserProfile?> ReadProfileAsync(HttpContext http,
        FitnessPlatformDbContext db, CancellationToken ct) =>
        db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == UserId(http), ct);

    private static List<string> ReadEquipment(string? stored) =>
        stored is null ? [] : JsonSerializer.Deserialize<List<string>>(stored) ?? [];

    private static async Task<IResult> GetEquipmentAsync(HttpContext http, FitnessPlatformDbContext db,
        ExerciseCatalogLibraryService catalog, CancellationToken ct)
    {
        var profile = await ReadProfileAsync(http, db, ct);
        if (profile is null) return Results.NotFound();
        return Results.Ok(new GymEquipmentResponse(profile.PreferredGymName, ReadEquipment(profile.PreferredGymEquipment),
            await catalog.EquipmentOptionsAsync(ct)));
    }

    private static async Task<IResult> SaveEquipmentAsync(SaveGymEquipmentRequest input, HttpContext http,
        FitnessPlatformDbContext db, ExerciseCatalogLibraryService catalog, CancellationToken ct)
    {
        if (input.AvailableEquipment is null || input.AvailableEquipment.Count > 60 ||
            input.AvailableEquipment.Any(item => item is null || item.Length > 100))
            return Results.BadRequest(new { Error = "Select up to 60 equipment items." });

        var profile = await db.UserProfiles.SingleOrDefaultAsync(item => item.UserId == UserId(http), ct);
        if (profile is null) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(profile.PreferredGymName) ||
            !string.Equals(profile.PreferredGymName, input.GymName, StringComparison.OrdinalIgnoreCase))
            return Results.Conflict(new { Error = "Your preferred gym changed. Refresh the gym page before saving equipment." });

        var availableOptions = await catalog.EquipmentOptionsAsync(ct);
        var selected = input.AvailableEquipment.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = ReadEquipment(profile.PreferredGymEquipment);
        var resolved = availableOptions.Concat(existing).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(selected.Contains).ToList();
        var serialized = JsonSerializer.Serialize(resolved);
        if (resolved.Count != selected.Count || serialized.Length > 4000)
            return Results.BadRequest(new { Error = "Choose equipment from the gym checklist." });

        profile.PreferredGymEquipment = serialized;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetAlternativesAsync(Guid exerciseId, HttpContext http, FitnessPlatformDbContext db,
        ExerciseCatalogLibraryService catalog, CancellationToken ct)
    {
        var profile = await ReadProfileAsync(http, db, ct);
        if (profile is null) return Results.NotFound();
        var name = profile.PreferredGymName;
        if (!string.Equals(profile.PlanningInjuries?.Trim(), "None", StringComparison.OrdinalIgnoreCase))
            return Results.Ok(new GymExerciseAlternatives(name, "Review any movement restrictions in My profile before using automated alternatives.", []));
        if (name is null || profile.PreferredGymEquipment is null)
            return Results.Ok(new GymExerciseAlternatives(name, "Save an equipment checklist for your preferred gym first.", []));

        var options = await catalog.FindEquipmentAlternativesAsync(exerciseId, ReadEquipment(profile.PreferredGymEquipment), ct);
        return options is null ? Results.NotFound() : Results.Ok(new GymExerciseAlternatives(name, null, options));
    }
}
