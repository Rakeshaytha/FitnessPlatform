using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.WorkoutSessions;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace FitnessPlatform.Api.Endpoints;

public static partial class WorkoutSessionEndpoints
{
    private const string RoutePrefix =
        "/api/member/workout-sessions";

    private const string EndpointTag =
        "Member Workout Sessions";

    public static void MapWorkoutSessionEndpoints(
        this WebApplication app)
    {
        var memberGroup = app.MapGroup(RoutePrefix);

        memberGroup.RequireAuthorization(
            policy => policy.RequireRole("Member"));

        memberGroup.WithTags(EndpointTag);

        memberGroup.MapWhoopWorkoutImport();

        memberGroup.MapPost("/apple-health/import", async (ImportHealthWorkoutsRequest request, HttpContext http,
            IWorkoutSessionChangeStore store, TimeProvider clock, CancellationToken ct) =>
            GetAuthenticatedUserId(http) is Guid userId
                ? (await new HealthWorkoutImport(store, clock).ImportAsync(userId, request, ct, HealthWorkoutImport.AppleHealth)).ToHttpResult()
                : Results.Unauthorized())
            .AddEndpointFilter<SerializableTransactionFilter>();

        memberGroup.MapPost("/health-connect/import", async (ImportHealthWorkoutsRequest request, HttpContext http,
            IWorkoutSessionChangeStore store, TimeProvider clock, CancellationToken ct) =>
            GetAuthenticatedUserId(http) is Guid userId
                ? (await new HealthWorkoutImport(store, clock).ImportAsync(userId, request, ct)).ToHttpResult()
                : Results.Unauthorized())
            .AddEndpointFilter<SerializableTransactionFilter>();

        memberGroup.MapGet("/{sessionId:guid}/exercises/{exerciseId:guid}/synced-workouts",
            async (Guid sessionId, Guid exerciseId, HttpContext http, IWorkoutSessionChangeStore store, TimeProvider clock, CancellationToken ct) =>
                GetAuthenticatedUserId(http) is Guid userId
                    ? (await new SyncedWorkoutUsage(store, clock).OptionsAsync(userId, sessionId, exerciseId, ct)).ToHttpResult()
                    : Results.Unauthorized());

        memberGroup.MapPost("/{sessionId:guid}/exercises/{exerciseId:guid}/synced-workouts",
            async (Guid sessionId, Guid exerciseId, UseSyncedWorkoutRequest request, HttpContext http,
                IWorkoutSessionChangeStore store, TimeProvider clock, CancellationToken ct) =>
                GetAuthenticatedUserId(http) is Guid userId
                    ? (await new SyncedWorkoutUsage(store, clock).ApplyAsync(userId, sessionId, exerciseId, request, ct)).ToHttpResult()
                    : Results.Unauthorized())
            .AddEndpointFilter<SerializableTransactionFilter>();

        memberGroup.MapGet("/{sessionId:guid}/health-export", async (Guid sessionId, HttpContext http,
            IWorkoutSessionChangeStore store, CancellationToken ct) =>
        {
            if (GetAuthenticatedUserId(http) is not Guid userId) return Results.Unauthorized();
            if (await store.GetMemberProfileIdAsync(userId, ct) is not Guid profileId ||
                await store.ReadOwnedSessionAsync(profileId, sessionId, ct) is not { } session)
                return Results.NotFound();
            var response = WorkoutSessionResponseMapper.MapSessionResponse(session);
            return response.CanExportToHealth ? Results.Ok(response) : Results.Conflict(new
            {
                Error = "Only completed workouts recorded in RepPath can be exported."
            });
        });

        memberGroup.MapGet("/exercises/{exerciseId:guid}/trend", async (Guid exerciseId, DateOnly? fromDate, DateOnly? toDate, Guid? assignmentId, HttpContext http,
            FitnessPlatform.Application.WorkoutSessions.WorkoutSessionReports reports, CancellationToken ct) =>
            (await reports.GetExerciseTrendAsync(exerciseId, GetAuthenticatedUserId(http), ct, fromDate, toDate, assignmentId)).ToHttpResult())
            .WithName("GetWorkoutExerciseTrend");

        memberGroup.MapGet("/analytics", async (DateOnly? fromDate, DateOnly? toDate,
            WorkoutAnalyticsGrouping? grouping, WorkoutAnalyticsInterval? interval, Guid? assignmentId, string? timeZoneId, HttpContext http,
            WorkoutSessionReports reports, CancellationToken ct) =>
            (await reports.GetAnalyticsAsync(GetAuthenticatedUserId(http), fromDate, toDate,
                grouping ?? WorkoutAnalyticsGrouping.Overall, interval ?? WorkoutAnalyticsInterval.Week, assignmentId, ct, timeZoneId)).ToHttpResult())
            .WithName("GetWorkoutAnalytics")
            .Produces<WorkoutAnalyticsResponse>();

        memberGroup.MapGet("/{sessionId:guid}/exercises/{exerciseId:guid}/substitutions", FindSubstitutionsAsync);
        memberGroup.MapPost("/{sessionId:guid}/exercises/{exerciseId:guid}/substitutions", ApplySubstitutionAsync)
            .AddEndpointFilter<SerializableTransactionFilter>();

        memberGroup.MapGet("/history", GetWorkoutSessionHistoryAsync)
            .WithName("GetWorkoutSessionHistory")
            .Produces<WorkoutSessionHistoryResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        memberGroup.MapGet("/{sessionId:guid}/summary", GetWorkoutSessionSummaryAsync)
            .WithName("GetWorkoutSessionSummary")
            .Produces<WorkoutSessionSummaryResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        memberGroup.MapGet("/personal-records/exercises", GetPersonalRecordExercisesAsync)
            .WithName("GetWorkoutPersonalRecordExercises")
            .Produces<List<WorkoutPersonalRecordExerciseResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        memberGroup.MapGet("/exercises/{exerciseId:guid}/personal-records", GetWorkoutPersonalRecordsAsync)
            .WithName("GetWorkoutPersonalRecords")
            .Produces<WorkoutExercisePersonalRecordsResponse>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        memberGroup.MapGet("/exercises/{exerciseId:guid}/progression", GetWorkoutProgressionAsync)
            .WithName("GetWorkoutProgression")
            .Produces<WorkoutExerciseProgressionResponse>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        memberGroup.MapPost("/log-exercise", async (LogExerciseRequest request, HttpContext http,
            DirectExerciseLogging logging, CancellationToken ct) =>
            (await logging.LogAsync(GetAuthenticatedUserId(http), request, ct)).ToHttpResult())
            .WithName("LogExercise")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(StatusCodes.Status201Created);

        memberGroup.MapPost("/manual/{sessionId:guid}/delete", async (Guid sessionId, DeleteManualWorkoutRequest request,
            HttpContext http, DirectExerciseLogging logging, CancellationToken ct) =>
            (await logging.DeleteAsync(GetAuthenticatedUserId(http), sessionId, request, ct)).ToHttpResult())
            .AddEndpointFilter<SerializableTransactionFilter>();

        memberGroup.MapPost("/offline-finish", async (FinishOfflineWorkoutRequest request, HttpContext http,
            WorkoutSessionChanges changes, CancellationToken ct) =>
            (await changes.FinishOfflineWorkoutAsync(request, GetAuthenticatedUserId(http), ct)).ToHttpResult())
            .AddEndpointFilter<SerializableTransactionFilter>();

        // Start a new workout session.
        memberGroup.MapPost(
            "/start",
            StartWorkoutSessionAsync)
            .WithName("StartWorkoutSession")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        // Retrieve the member's unfinished workout session.
        memberGroup.MapGet(
            "/active",
            GetActiveWorkoutSessionAsync)
            .WithName("GetActiveWorkoutSession")
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // Retrieve a specific workout session owned by the member.
        memberGroup.MapGet(
            "/{sessionId:guid}",
            GetWorkoutSessionByIdAsync)
            .WithName("GetWorkoutSessionById")
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // Start a specific exercise within a workout session.
        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/start",
            StartWorkoutSessionExerciseAsync)
            .WithName("StartWorkoutSessionExercise")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);


        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/sets",
            AddWorkoutSessionSetAsync)
            .WithName("AddWorkoutSessionSet")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPut(
            "/{sessionId:guid}/notes",
            UpdateWorkoutSessionNotesAsync)
            .WithName("UpdateWorkoutSessionNotes")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/pause",
            PauseWorkoutSessionAsync)
            .WithName("PauseWorkoutSession")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/resume",
            ResumeWorkoutSessionAsync)
            .WithName("ResumeWorkoutSession")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/complete",
            CompleteWorkoutSessionAsync)
            .WithName("CompleteWorkoutSession")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/cancel",
            CancelWorkoutSessionAsync)
            .WithName("CancelWorkoutSession")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPut(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/notes",
            UpdateWorkoutSessionExerciseNotesAsync)
            .WithName("UpdateWorkoutSessionExerciseNotes")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/skip",
            SkipWorkoutSessionExerciseAsync)
            .WithName("SkipWorkoutSessionExercise")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/complete",
            CompleteWorkoutSessionExerciseAsync)
            .WithName("CompleteWorkoutSessionExercise")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/reopen",
            ReopenWorkoutSessionExerciseAsync)
            .WithName("ReopenWorkoutSessionExercise")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPatch("/{sessionId:guid}/exercises/{exerciseId:guid}/sets/{setId:guid}/duration",
            async (Guid sessionId, Guid exerciseId, Guid setId, CorrectCompletedSetDurationRequest request,
                HttpContext httpContext, WorkoutSessionChanges changes, CancellationToken cancellationToken) =>
                (await changes.CorrectCompletedSetDurationAsync(sessionId, exerciseId, setId, request,
                    GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult())
            .AddEndpointFilter<SerializableTransactionFilter>();

        memberGroup.MapPut(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/sets/{setId:guid}",
            UpdateWorkoutSessionSetAsync)
            .WithName("UpdateWorkoutSessionSet")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/sets/{setId:guid}/complete",
            CompleteWorkoutSessionSetAsync)
            .WithName("CompleteWorkoutSessionSet")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapPost(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/sets/{setId:guid}/skip",
            SkipWorkoutSessionSetAsync)
            .WithName("SkipWorkoutSessionSet")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        memberGroup.MapDelete(
            "/{sessionId:guid}/exercises/{exerciseId:guid}/sets/{setId:guid}",
            DeleteWorkoutSessionSetAsync)
            .WithName("DeleteWorkoutSessionSet")
            .AddEndpointFilter<SerializableTransactionFilter>()
            .Produces<WorkoutSessionDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
    }
    private static async Task<IResult> StartWorkoutSessionAsync(
        StartWorkoutSessionRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.StartWorkoutSessionAsync(request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> GetActiveWorkoutSessionAsync(
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.GetActiveWorkoutSessionAsync(GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> GetWorkoutSessionByIdAsync(
        Guid sessionId,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.GetWorkoutSessionByIdAsync(sessionId, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> StartWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.StartWorkoutSessionExerciseAsync(sessionId, exerciseId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> AddWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        AddWorkoutSessionSetRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.AddWorkoutSessionSetAsync(sessionId, exerciseId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> UpdateWorkoutSessionNotesAsync(
        Guid sessionId,
        UpdateWorkoutSessionNotesRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.UpdateWorkoutSessionNotesAsync(sessionId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> PauseWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.PauseWorkoutSessionAsync(sessionId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> ResumeWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.ResumeWorkoutSessionAsync(sessionId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> CompleteWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.CompleteWorkoutSessionAsync(sessionId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> CancelWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.CancelWorkoutSessionAsync(sessionId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> UpdateWorkoutSessionExerciseNotesAsync(
        Guid sessionId,
        Guid exerciseId,
        UpdateWorkoutSessionExerciseNotesRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.UpdateWorkoutSessionExerciseNotesAsync(sessionId, exerciseId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> CompleteWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.CompleteWorkoutSessionExerciseAsync(sessionId, exerciseId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> ReopenWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.ReopenWorkoutSessionExerciseAsync(sessionId, exerciseId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> SkipWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        SkipWorkoutSessionExerciseRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.SkipWorkoutSessionExerciseAsync(sessionId, exerciseId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> UpdateWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        UpdateWorkoutSessionSetRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.UpdateWorkoutSessionSetAsync(sessionId, exerciseId, setId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> CompleteWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        CompleteWorkoutSessionSetRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.CompleteWorkoutSessionSetAsync(sessionId, exerciseId, setId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> SkipWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        SkipWorkoutSessionSetRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.SkipWorkoutSessionSetAsync(sessionId, exerciseId, setId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static async Task<IResult> DeleteWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        [FromBody] WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        WorkoutSessionChanges changes,
        CancellationToken cancellationToken) =>
        (await changes.DeleteWorkoutSessionSetAsync(sessionId, exerciseId, setId, request, GetAuthenticatedUserId(httpContext), cancellationToken)).ToHttpResult();

    private static Guid? GetAuthenticatedUserId(
        HttpContext httpContext)
    {
        var userIdClaim =
            httpContext.User.FindFirstValue("sub");

        if (!Guid.TryParse(userIdClaim, out var userId)
            || userId == Guid.Empty)
        {
            return null;
        }

        return userId;
    }
}
