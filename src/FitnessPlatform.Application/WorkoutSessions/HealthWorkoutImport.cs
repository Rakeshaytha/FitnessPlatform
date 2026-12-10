using System.Security.Cryptography;
using System.Text;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed class HealthWorkoutImport(IWorkoutSessionChangeStore store, TimeProvider clock)
{
    public const string HealthConnect = "Health Connect";
    public const string AppleHealth = "Apple Health";
    public const string Whoop = "WHOOP";
    private static readonly HashSet<string> SupportedActivities = new(StringComparer.Ordinal)
    {
        "Running", "Walking", "Cycling", "Elliptical", "Rowing", "Swimming"
    };

    public async Task<WorkoutSessionChangeResult> ImportAsync(Guid userId, ImportHealthWorkoutsRequest request, CancellationToken ct, string source = HealthConnect)
    {
        var now = clock.GetUtcNow();
        if (request.Workouts is not { Count: > 0 and <= 100 } || request.Workouts.Any(item => item is null ||
                item.Activity is null || !SupportedActivities.Contains(item.Activity) ||
                item.ProviderId is { Length: > 200 } || item.DistanceMeters is < 0 or > 500000 ||
                (item.End - item.Start).TotalSeconds is < 1 or > 86400 || item.End > now.AddMinutes(5)))
            return WorkoutSessionChangeResult.BadRequest(new { Error = "Provide up to 100 completed supported workouts." });

        var profile = await store.GetMemberProfileIdAsync(userId, ct);
        if (profile is not Guid profileId)
            return WorkoutSessionChangeResult.NotFound(new { Error = "Set up your profile before importing workouts." });

        var imported = 0;
        foreach (var item in request.Workouts)
        {
            var sessionKey = string.IsNullOrWhiteSpace(item.ProviderId)
                ? $"{profileId:D}|{item.Activity}|{item.Start.UtcTicks}|{item.End.UtcTicks}"
                : $"{profileId:D}|{source}|{item.ProviderId.Trim()}";
            var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(sessionKey)).AsSpan(0, 16));
            var duration = (int)(item.End - item.Start).TotalSeconds;
            var distance = item.DistanceMeters is decimal metres ? Math.Round(metres, 2) : (decimal?)null;
            if (await store.FindSessionForChangeAsync(profileId, id, ct) is { } existing)
            {
                if (existing.HealthSource == source && existing.WorkoutDayName == item.Activity &&
                    (existing.StartedAtUtc != item.Start.UtcDateTime || existing.CompletedAtUtc != item.End.UtcDateTime ||
                        (distance.HasValue && existing.HealthDistanceMeters != distance)))
                {
                    existing.StartedAtUtc = item.Start.UtcDateTime;
                    existing.CompletedAtUtc = item.End.UtcDateTime;
                    existing.WorkoutDate = DateOnly.FromDateTime(item.Start.DateTime);
                    existing.TotalDurationSeconds = duration;
                    existing.HealthDistanceMeters = distance ?? existing.HealthDistanceMeters;
                    if (await store.FindLinkedHealthExerciseAsync(existing.Id, ct) is { } linked &&
                        linked.Sets.SingleOrDefault(set => set.Status == WorkoutSessionSetStatuses.Completed) is { } working)
                    {
                        working.ActualDurationSeconds = duration;
                        working.ActualDistanceMeters = existing.HealthDistanceMeters;
                        working.UpdatedAtUtc = now.UtcDateTime;
                    }
                    await store.SaveChangeAsync(existing, existing.RowVersion, now.UtcDateTime, ct);
                }
                continue;
            }
            if (await store.HasMatchingHealthWorkoutAsync(profileId, item.Activity, item.Start.UtcDateTime, item.End.UtcDateTime, ct))
                continue;

            await store.AddSessionAsync(new WorkoutSession
            {
                Id = id, UserProfileId = profileId, HealthSource = source, HealthDistanceMeters = distance,
                WorkoutPlanName = source, WorkoutDayName = item.Activity,
                WorkoutDate = DateOnly.FromDateTime(item.Start.DateTime), TimeZoneId = "UTC",
                Status = WorkoutSessionStatuses.Completed, StartedAtUtc = item.Start.UtcDateTime,
                CompletedAtUtc = item.End.UtcDateTime, TotalDurationSeconds = duration,
                CreatedAtUtc = now.UtcDateTime, UpdatedAtUtc = now.UtcDateTime
            }, ct);
            imported++;
        }

        return WorkoutSessionChangeResult.Ok(new HealthWorkoutImportResult(imported, request.Workouts.Count - imported));
    }
}
