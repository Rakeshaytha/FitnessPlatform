using System.Text.Json;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi
{
    private readonly string offlinePlanKey = MemberStorageKey(accessToken, "offline-plan");
    private readonly string offlinePlanIndexKey = MemberStorageKey(accessToken, "offline-plan-index");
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
            var key = $"{offlinePlanKey}-{id}";
            await SecureStorage.Default.SetAsync(key, JsonSerializer.Serialize(cached));
            var saved = await SecureStorage.Default.GetAsync(offlinePlanIndexKey);
            var index = saved is null ? new HashSet<string>() : JsonSerializer.Deserialize<HashSet<string>>(saved) ?? [];
            if (index.Add(key))
                await SecureStorage.Default.SetAsync(offlinePlanIndexKey, JsonSerializer.Serialize(index));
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

    internal async Task ClearPlanSnapshotsAsync()
    {
        try
        {
            var saved = await SecureStorage.Default.GetAsync(offlinePlanIndexKey);
            var index = saved is null ? null : JsonSerializer.Deserialize<HashSet<string>>(saved);
            if (index is not null)
            {
                foreach (var key in index)
                    SecureStorage.Default.Remove(key);
            }
            SecureStorage.Default.Remove(offlinePlanIndexKey);
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            SecureStorage.Default.Remove(offlinePlanIndexKey);
        }
    }

    private sealed record PlanCacheEntry<T>(DateTimeOffset StoredAt, T Value);
}
