using System.Net;

namespace FitnessPlatform.Contracts.WorkoutSessions;

public sealed record OfflineSyncIssue(int StatusCode, string Message, DateTimeOffset RecordedAtUtc);

public static class OfflineSyncPolicy
{
    public static bool IsTransientStatus(HttpStatusCode? statusCode) =>
        statusCode is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
        (int)statusCode.Value >= 500;

    public static bool IsAuthFailure(HttpStatusCode? statusCode) =>
        statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    public static bool RequiresUserResolution(HttpStatusCode? statusCode) =>
        statusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            or HttpStatusCode.Gone or HttpStatusCode.UnprocessableEntity;

    public static TimeSpan RetryDelay(int consecutiveFailures)
    {
        if (consecutiveFailures <= 0) return TimeSpan.FromSeconds(5);
        var seconds = Math.Min(60, 5 * (1 << Math.Min(consecutiveFailures, 4)));
        return TimeSpan.FromSeconds(seconds);
    }

    public static string DescribeIssue(HttpStatusCode statusCode, string? serverMessage)
    {
        if (!string.IsNullOrWhiteSpace(serverMessage))
            return serverMessage.Trim();

        return statusCode switch
        {
            HttpStatusCode.Conflict => "This workout changed on another device or plan version. Retry or keep the server version.",
            HttpStatusCode.NotFound => "This workout or exercise is no longer available on the server.",
            HttpStatusCode.Gone => "This workout version is no longer available on the server.",
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => "This workout entry could not be validated by the server.",
            _ => "This workout change could not be synced automatically."
        };
    }
}
