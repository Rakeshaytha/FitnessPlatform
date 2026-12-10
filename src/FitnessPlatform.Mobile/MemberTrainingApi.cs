using System.Net;
using FitnessPlatform.Contracts.Profiles;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Mobile;

internal sealed partial class MemberTrainingApi(string accessToken)
{
    internal bool HasActivePlusMembership { get; set; }

    internal const string PlansPath = "api/member/workout-plans";
    internal const string SessionsPath = "api/member/workout-sessions";

    private const string PlanningIntakePath = "api/member/planning-intake/";
    private readonly SemaphoreSlim planningIntakeLock = new(1);
    private readonly string planningIntakeStorageKey = MemberStorageKey(accessToken, "pending-planning-intake");
    private readonly string workoutCompletionStorageKey = MemberStorageKey(accessToken, "pending-workout-completion");
    private readonly SemaphoreSlim workoutCompletionLock = new(1);

    public event Action<WorkoutSessionDetailResponse>? WorkoutCompletionSynced;

    public async Task<bool> SyncPendingWorkoutAsync(bool includeQuarantined = true, CancellationToken cancellationToken = default)
    {
        var transient = await SyncExerciseLogsAsync(includeQuarantined, cancellationToken);
        transient |= await SyncOfflinePlanWorkoutsAsync(includeQuarantined, cancellationToken);
        transient |= await SyncHistoryChangesAsync(includeQuarantined, cancellationToken);
        WorkoutSessionDetailResponse? completed;
        try
        {
            completed = await RetryWorkoutCompletionAsync();
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            return true;
        }
        if (completed is null) return transient;
        WorkoutCompletionSynced?.Invoke(completed);
        await HealthWorkoutSync.ExportAfterCompletionAsync(completed.Session);
        return transient;
    }

    internal async Task<bool> HasPendingOfflineWorkAsync() =>
        (await PendingExerciseLogsAsync()).Count > 0 ||
        (await PendingHistoryChangesAsync()).Count > 0 ||
        (await PendingPlanWorkoutsAsync()).Count > 0 ||
        await ReadPendingWorkoutCompletionAsync() is not null;

    internal async Task ClearLocalOfflineDataAsync()
    {
        await ClearPlanSnapshotsAsync();
        foreach (var key in new[]
        {
            exerciseQueueKey, attemptedExerciseQueueKey, exerciseIssuesKey,
            historyQueueKey, historyIssuesKey,
            offlinePlanWorkoutKey, offlinePlanIssuesKey,
            workoutCompletionStorageKey, planningIntakeStorageKey
        })
        {
            SecureStorage.Default.Remove(key);
        }
    }

    public async Task<WorkoutSessionDetailResponse?> CompleteWorkoutAsync(Guid sessionId, string rowVersion, bool finishUnfinishedExercises = false)
    {
        await workoutCompletionLock.WaitAsync();
        try
        {
            var pending = await ReadPendingWorkoutCompletionAsync();
            if (pending is not null && pending.SessionId != sessionId)
                throw new WorkoutRequestException("Sync your previous workout before completing another one.", HttpStatusCode.Conflict);

            pending ??= new(sessionId, rowVersion, finishUnfinishedExercises);
            await SecureStorage.Default.SetAsync(workoutCompletionStorageKey, JsonSerializer.Serialize(pending));
            return await SendWorkoutCompletionAsync(pending);
        }
        finally
        {
            workoutCompletionLock.Release();
        }
    }

    public async Task<WorkoutSessionDetailResponse?> RetryWorkoutCompletionAsync()
    {
        await workoutCompletionLock.WaitAsync();
        try
        {
            var pending = await ReadPendingWorkoutCompletionAsync();
            return pending is null ? null : await SendWorkoutCompletionAsync(pending);
        }
        finally
        {
            workoutCompletionLock.Release();
        }
    }

    private async Task<PendingWorkoutCompletion?> ReadPendingWorkoutCompletionAsync()
    {
        var saved = await SecureStorage.Default.GetAsync(workoutCompletionStorageKey);
        return saved is null ? null : JsonSerializer.Deserialize<PendingWorkoutCompletion>(saved);
    }

    private async Task<WorkoutSessionDetailResponse?> SendWorkoutCompletionAsync(PendingWorkoutCompletion pending)
    {
        var path = $"{SessionsPath}/{pending.SessionId}";
        try
        {
            WorkoutSessionDetailResponse saved;
            try
            {
                saved = await PostAsync<WorkoutSessionDetailResponse>($"{path}/complete",
                    new WorkoutSessionConcurrencyRequest { RowVersion = pending.RowVersion, FinishUnfinishedExercises = pending.FinishUnfinishedExercises });
            }
            catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.Conflict)
            {
                var current = await GetAsync<WorkoutSessionDetailResponse>(path);
                if (current.Session.Status != "Completed")
                {
                    SecureStorage.Default.Remove(workoutCompletionStorageKey);
                    throw;
                }

                saved = current;
            }

            SecureStorage.Default.Remove(workoutCompletionStorageKey);
            return saved;
        }
        catch (HttpRequestException error) when (error.StatusCode is null || (int)error.StatusCode.Value >= 500)
        {
            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
    }

    private sealed record PendingWorkoutCompletion(Guid SessionId, string RowVersion, bool FinishUnfinishedExercises = false);
    private MemberPlanningIntake? pendingPlanningIntake;
    private bool planningIntakeLoaded;
    private MemberAppSettings? lastSettings;

    public async Task<bool> SavePlanningIntakeAsync(MemberPlanningIntake intake)
    {
        await planningIntakeLock.WaitAsync();
        try
        {
            await SecureStorage.Default.SetAsync(planningIntakeStorageKey, JsonSerializer.Serialize(intake));
            pendingPlanningIntake = intake;
            planningIntakeLoaded = true;
            return await TrySyncPlanningIntakeAsync();
        }
        finally
        {
            planningIntakeLock.Release();
        }
    }

    public async Task<MemberPlanningIntake> ReadPlanningIntakeAsync()
    {
        await planningIntakeLock.WaitAsync();
        try
        {
            if (!await TrySyncPlanningIntakeAsync() && pendingPlanningIntake is { } pending)
                return pending;

            return await ReadAsync<MemberPlanningIntake>(await SendCoreAsync(HttpMethod.Get, PlanningIntakePath));
        }
        finally
        {
            planningIntakeLock.Release();
        }
    }

    // The caller holds planningIntakeLock so a newer submission cannot be cleared by an older request.
    private async Task<bool> TrySyncPlanningIntakeAsync()
    {
        if (!planningIntakeLoaded)
        {
            var saved = await SecureStorage.Default.GetAsync(planningIntakeStorageKey);
            pendingPlanningIntake = saved is null ? null : JsonSerializer.Deserialize<MemberPlanningIntake>(saved);
            planningIntakeLoaded = true;
        }

        if (pendingPlanningIntake is not { } intake)
            return true;

        try
        {
            using var response = await SendCoreAsync(HttpMethod.Put, PlanningIntakePath + "?preserveGym=true", intake);
            SecureStorage.Default.Remove(planningIntakeStorageKey);
            pendingPlanningIntake = null;
            return true;
        }
        catch (HttpRequestException error) when (error.StatusCode is null || (int)error.StatusCode.Value >= 500)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }
    internal static string MemberStorageKey(string token, string scope)
    {
        // The subject partitions local storage. The server still validates the token on every request.
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
        using var claims = JsonDocument.Parse(Convert.FromBase64String(payload));
        var memberId = claims.RootElement.GetProperty("sub").GetGuid();
        return $"reppath-{scope}-{memberId:D}";
    }

    private MobileHealthWorkoutSync? healthWorkoutSync;
    internal MobileHealthWorkoutSync HealthWorkoutSync => healthWorkoutSync ??= new(this);

    public async Task<MemberAppSettings> ReadSettingsAsync()
    {
        try { return lastSettings = await GetAsync<MemberAppSettings>("api/member/settings"); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        { return lastSettings ?? new(); }
    }

    public async Task SaveSettingsAsync(MemberAppSettings value)
    {
        await PutAsync("api/member/settings", value);
        lastSettings = value;
    }

    public async Task<List<MemberTrainingPlan>> ListAsync()
    {
        try
        {
            RequireWorkoutConnectivity();
            var plans = await GetAsync<List<MemberTrainingPlan>>($"{PlansPath}/training");
            await StorePlanSnapshotAsync("list", plans);
            return plans;
        }
        catch (HttpRequestException error) when (error.StatusCode is null)
        {
            return await ReadPlanSnapshotAsync<List<MemberTrainingPlan>>("list") ?? throw new WorkoutRequestException(
                "Open My Plans while connected to make them available offline.", HttpStatusCode.ServiceUnavailable);
        }
    }

    public Task<MemberWorkoutPlanDetailResponse> GetAsync(Guid assignmentId) =>
        GetAsync<MemberWorkoutPlanDetailResponse>($"{PlansPath}/training/{assignmentId}");


    public async Task<T> GetAsync<T>(string path) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Get, path));

    public async Task<T?> GetOptionalAsync<T>(string path) where T : class
    {
        var response = await SendAsync(HttpMethod.Get, path);
        if (response.StatusCode != HttpStatusCode.NoContent)
            return await ReadAsync<T>(response);

        response.Dispose();
        return null;
    }

    public async Task<T> PostAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Post, path, body));

    public async Task PostAsync(string path, object body)
    {
        using var response = await SendAsync(HttpMethod.Post, path, body);
    }

    public async Task<T> PatchAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Patch, path, body));

    public async Task<T> PutAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Put, path, body));

    public async Task<T> DeleteAsync<T>(string path, object body) where T : class =>
        await ReadAsync<T>(await SendAsync(HttpMethod.Delete, path, body));

    public async Task PutAsync(string path, object body)
    {
        using var response = await SendAsync(HttpMethod.Put, path, body);
    }

    public async Task DeleteAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Delete, path);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        using (response)
            return await response.Content.ReadFromJsonAsync<T>()
                ?? throw new System.Text.Json.JsonException("RepPath returned an empty response.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        await planningIntakeLock.WaitAsync();
        try
        {
            if (!await TrySyncPlanningIntakeAsync() && IsPlanningRequest(path, method))
                throw new WorkoutRequestException(
                    "Planning is paused until your safety information syncs.", HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            planningIntakeLock.Release();
        }

        var response = await SendCoreAsync(method, path, body);
#if REPPATH_PRODUCT_ANALYTICS
        if (method == HttpMethod.Post)
        {
            var route = path.Split('/');
            var milestone = route switch
            {
                ["api", "member", "workout-plans", _, "select"] => "plan-started",
                ["api", "member", "workout-sessions", _, "exercises", _, "sets", _, "complete"] => "first-workout-logged",
                ["api", "member", "workout-sessions", _, "complete"] => "first-workout-completed",
                _ => null
            };
            if (milestone is not null) _ = RecordProductMilestoneAsync(milestone);
        }

#endif
        return response;
    }

#if REPPATH_PRODUCT_ANALYTICS
    private async Task RecordProductMilestoneAsync(string milestone)
    {
        var platform = DeviceInfo.Platform == DevicePlatform.iOS ? "ios" : "android";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/member/privacy/product-milestones");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(new RecordProductMilestone(milestone, platform));
        try
        {
            using var response = await RepPathApi.Client.SendAsync(request, timeout.Token);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            // Optional telemetry must not delay or interrupt workout logging.
        }
    }

#endif

    private static bool IsPlanningRequest(string path, HttpMethod method) =>
        path.StartsWith("api/member/planning-suggestions", StringComparison.Ordinal) ||
        path.StartsWith("api/member/nutrition/samples", StringComparison.Ordinal) ||
        (method == HttpMethod.Post &&
            (path.StartsWith(PlansPath + "/", StringComparison.Ordinal) ||
             path.StartsWith("api/member/nutrition/drafts", StringComparison.Ordinal) ||
             path.StartsWith("api/member/trainer-plan-requests", StringComparison.Ordinal)));

    private async Task<HttpResponseMessage> SendCoreAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        var response = await RepPathApi.Client.SendAsync(request);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            if ((path.StartsWith(SessionsPath + "/", StringComparison.Ordinal) ||
                 path.StartsWith("api/member/trainer-plan-requests/", StringComparison.Ordinal) ||
                 path.StartsWith("api/member/privacy/deletion", StringComparison.Ordinal)) &&
                response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable)
            {
                WorkoutRequestError? detail = null;
                try { detail = await response.Content.ReadFromJsonAsync<WorkoutRequestError>(); }
                catch (System.Text.Json.JsonException) { }
                if (!string.IsNullOrWhiteSpace(detail?.Error))
                    throw new WorkoutRequestException(detail.Error, response.StatusCode);
            }
            throw new HttpRequestException("RepPath could not complete the request.", null, response.StatusCode);
        }
    }
}

internal sealed record WorkoutRequestError(string? Error);

internal sealed class WorkoutRequestException(string message, HttpStatusCode status)
    : HttpRequestException(message, null, status);

internal static class RepPathApi
{
    public static HttpClient Client { get; } = new()
    {
        BaseAddress = ApiAddress(),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static Uri? ApiAddress()
    {
        var configured = typeof(RepPathApi).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "RepPathApiBaseUrl")?.Value;
        if (Uri.TryCreate(configured?.TrimEnd('/') + "/", UriKind.Absolute, out var address) &&
            address.Scheme == Uri.UriSchemeHttps)
            return address;
#if DEBUG && ANDROID
        return new Uri("http://127.0.0.1:5192/");
#else
        return null;
#endif
    }
}
