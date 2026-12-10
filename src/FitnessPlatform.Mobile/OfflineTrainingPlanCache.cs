using System.Text.Json;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi
{
    private readonly string offlinePlanKey = MemberStorageKey(accessToken, "offline-plan");
    private readonly long offlineSessionExpiry = ReadExpiry(accessToken);

    internal bool CanOpenOffline => offlineSessionExpiry > DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private static long ReadExpiry(string token)
    {
        try
        {
            var value = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(value.PadRight((value.Length + 3) / 4 * 4, '=')));
            return claims.RootElement.TryGetProperty("exp", out var expiry) && expiry.TryGetInt64(out var seconds) ? seconds : 0;
        }
        catch (Exception error) when (error is FormatException or JsonException or IndexOutOfRangeException)
        {
            return 0;
        }
    }

    internal static void RequireWorkoutConnectivity()
    {
        if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
            throw new HttpRequestException("No network connection.");
    }

    internal async Task StorePlanSnapshotAsync<T>(string id, T snapshot)
    {
        try
        {
            var cached = new PlanCacheEntry<T>(DateTimeOffset.UtcNow, snapshot);
            await SecureStorage.Default.SetAsync($"{offlinePlanKey}-{id}", JsonSerializer.Serialize(cached));
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            // A local cache failure must not prevent loading a plan from the API.
        }
    }

    internal async Task<T?> ReadPlanSnapshotAsync<T>(string id) where T : class
    {
        if (!CanOpenOffline) return null;
        try
        {
            var value = await SecureStorage.Default.GetAsync($"{offlinePlanKey}-{id}");
            var cached = value is null ? null : JsonSerializer.Deserialize<PlanCacheEntry<T>>(value);
            return cached is not null && cached.StoredAt.AddHours(24) >= DateTimeOffset.UtcNow ? cached.Value : null;
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    private sealed record PlanCacheEntry<T>(DateTimeOffset StoredAt, T Value);
}
