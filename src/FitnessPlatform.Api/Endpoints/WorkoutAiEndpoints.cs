using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Api.Endpoints;

internal static class WorkoutAiEndpoints
{
    internal const string PreferenceKey = "workout-ai-consent";
    internal const string RateLimitPolicy = "workout-ai";
    private const string Version = "google-gemini-workout-recap-v2";
    private const string DefaultModel = "gemini-3.1-flash-lite";

    public static void MapWorkoutAi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/member").RequireAuthorization(policy => policy.RequireRole("Member"));
        group.MapGet("/privacy/ai-consent", ReadAsync);
        group.MapPut("/privacy/ai-consent", SaveAsync).AddEndpointFilter<SerializableTransactionFilter>();
        group.MapPost("/workout-sessions/{sessionId:guid}/recap/explain", ExplainAsync)
            .RequireRateLimiting(RateLimitPolicy);
    }

    private static async Task<IResult> ReadAsync(HttpContext http, IAppPreferenceStore store,
        IConfiguration config, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
        return Results.Ok(await CurrentAsync(userId, store, config, ct));
    }

    private static async Task<IResult> SaveAsync(UpdateWorkoutAiConsent input, HttpContext http,
        IAppPreferenceStore store, IConfiguration config, TimeProvider clock, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
        if (input.Version != Version) return Results.Conflict(new { Error = "Review the latest AI agreement." });
        if (input.Decision is not ("Agree" or "Reject")) return Results.BadRequest(new { Error = "Choose Agree or Reject." });

        var current = await CurrentAsync(userId, store, config, ct);
        if (current.Decision == input.Decision) return Results.Ok(current);
        var saved = current with { Decision = input.Decision, DecidedAtUtc = clock.GetUtcNow() };
        await store.SaveAsync(PreferenceKey, userId, saved, ct);
        return Results.Ok(saved);
    }

    private static async Task<WorkoutAiConsent> CurrentAsync(Guid userId, IAppPreferenceStore store,
        IConfiguration config, CancellationToken ct)
    {
        var stored = await store.ReadAsync<WorkoutAiConsent>(PreferenceKey, userId, ct);
        var available = !string.IsNullOrWhiteSpace(config["Gemini:ApiKey"]);
        return stored?.Version == Version
            ? stored with { Available = available }
            : new(Version, null, null, available);
    }

    private static async Task<IResult> ExplainAsync(Guid sessionId, HttpContext http, IAppPreferenceStore preferences,
        IWorkoutSessionChangeStore workouts, IConfiguration config, IHttpClientFactory clients, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
        if (await workouts.GetMemberProfileIdAsync(userId, ct) is not Guid profileId ||
            await workouts.ReadOwnedSessionAsync(profileId, sessionId, ct) is not { } session)
            return Results.NotFound();

        var recap = WorkoutRecap.From(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
        if (recap is null) return Results.Ok(new WorkoutAiExplanation(null));

        var consent = await CurrentAsync(userId, preferences, config, ct);
        if (!consent.Agreed) return Results.Ok(new WorkoutAiExplanation(null, ConsentRequired: true));
        if (!consent.Available) return Results.Ok(new WorkoutAiExplanation(null));

        var model = config["Gemini:Model"] ?? DefaultModel;
        if (!Regex.IsMatch(model, @"\Agemini-[A-Za-z0-9.-]+\z")) return Results.Ok(new WorkoutAiExplanation(null));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var client = clients.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent");
        request.Headers.Add("x-goog-api-key", config["Gemini:ApiKey"]);
        request.Content = JsonContent.Create(new
        {
            systemInstruction = new { parts = new[] { new { text =
                "If a first-set target is supplied, explain in one short sentence why it is supported by the logged reps. " +
                "Otherwise summarize the rep pattern in one short sentence without suggesting a target. " +
                "Use only the supplied facts. Do not add numbers, digits (0-9), targets, exercise names or health advice." } } },
            contents = new[] { new { parts = new[] { new { text =
                JsonSerializer.Serialize(new { loggedReps = recap.Reps, suggestedReps = recap.NextReps }) } } } },
            generationConfig = new { maxOutputTokens = 192, thinkingConfig = new { thinkingLevel = "MINIMAL" } }
        });

        try
        {
            using var response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode) return Results.Ok(new WorkoutAiExplanation(null));
            var body = await response.Content.ReadFromJsonAsync<GeminiAnswer>(cancellationToken: timeout.Token);
            var text = body?.Candidates?.FirstOrDefault()?.Content?.Parts?
                .FirstOrDefault(part => part.Thought != true)?.Text?.Trim();
            if (text is { Length: > 0 and <= 300 } && !text.Any(char.IsDigit))
                return Results.Ok(new WorkoutAiExplanation(text));
        }
        catch (Exception error) when (error is HttpRequestException or JsonException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            // Provider failures do not affect the saved workout or its recap.
        }

        return Results.Ok(new WorkoutAiExplanation(null));
    }

    private sealed record GeminiAnswer(List<GeminiCandidate>? Candidates);
    private sealed record GeminiCandidate(GeminiContent? Content);
    private sealed record GeminiContent(List<GeminiPart>? Parts);
    private sealed record GeminiPart(string? Text, bool? Thought);
}
