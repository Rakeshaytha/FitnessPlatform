using FitnessPlatform.Api.Filters;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        // Step 1: Resolve the authenticated user.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // Step 2: Validate the incoming request.
        var validationError =
            WorkoutSessionRequestValidator.Validate(request);

        if (validationError is not null)
        {
            return Results.BadRequest(new
            {
                Error = validationError
            });
        }

        // Step 3: Resolve the authenticated member profile.
        var profileId = await GetMemberProfileIdAsync(
            db,
            userId.Value,
            cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // Step 4: Retrieve the member's requested assignment.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .Include(x => x.WorkoutPlan)
            .SingleOrDefaultAsync(
                x => x.Id == request.MemberWorkoutPlanAssignmentId
                    && x.UserProfileId == profileId.Value,
                cancellationToken);

        if (assignment is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout plan assignment not found.",
                Code = "WORKOUT_ASSIGNMENT_NOT_FOUND"
            });
        }

        // Step 5: Verify the assignment is active.
        if (!string.Equals(
            assignment.Status,
            "Active",
            StringComparison.Ordinal))
        {
            return Results.Conflict(new
            {
                Error = "Only active workout plan assignments can be used to start a workout.",
                Code = "WORKOUT_ASSIGNMENT_NOT_ACTIVE"
            });
        }

        // Step 6: Resolve the requested time zone.
        TimeZoneInfo timeZone;

        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(
                request.TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return Results.BadRequest(new
            {
                Error = "Invalid or unsupported time zone ID.",
                Code = "INVALID_TIME_ZONE"
            });
        }
        catch (InvalidTimeZoneException)
        {
            return Results.BadRequest(new
            {
                Error = "Invalid time zone configuration.",
                Code = "INVALID_TIME_ZONE"
            });
        }

        // Step 7: Capture the server-generated UTC timestamp.
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        // Step 8: Calculate the member's local workout date.
        var localDateTime = TimeZoneInfo.ConvertTimeFromUtc(
            utcNow,
            timeZone);

        var workoutDate = DateOnly.FromDateTime(
            localDateTime);

        // Step 9: Verify the assignment has started.
        if (workoutDate < assignment.StartDate)
        {
            return Results.Conflict(new
            {
                Error = "The workout plan assignment has not started yet.",
                Code = "WORKOUT_ASSIGNMENT_NOT_STARTED"
            });
        }

        // Step 10: Verify the assignment has not expired.
        if (assignment.EndDate.HasValue
            && workoutDate > assignment.EndDate.Value)
        {
            return Results.Conflict(new
            {
                Error = "The workout plan assignment has expired.",
                Code = "WORKOUT_ASSIGNMENT_EXPIRED"
            });
        }

        // Step 11: Retrieve the requested workout day
        // from the member's exact assigned workout plan.
        var workoutDay = await db.WorkoutPlanDays
            .AsNoTracking()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Exercise)
            .SingleOrDefaultAsync(
                x => x.Id == request.WorkoutPlanDayId
                    && x.WorkoutPlanId == assignment.WorkoutPlanId,
                cancellationToken);

        if (workoutDay is null)
        {
            return Results.NotFound(new
            {
                Error = "The requested workout day was not found in your assigned workout plan.",
                Code = "WORKOUT_DAY_NOT_FOUND"
            });
        }

        // Step 12: Prevent workout sessions on rest days.
        if (workoutDay.IsRestDay)
        {
            return Results.Conflict(new
            {
                Error = "A workout session cannot be started for a rest day.",
                Code = "WORKOUT_DAY_IS_REST_DAY"
            });
        }

        // Step 13: Verify the training day contains exercises.
        if (workoutDay.Exercises.Count == 0)
        {
            return Results.Conflict(new
            {
                Error = "The requested workout day does not contain any exercises.",
                Code = "WORKOUT_DAY_HAS_NO_EXERCISES"
            });
        }


        // Step 14: Check whether the member already has
        // an unfinished workout session.
        var existingSession = await db.WorkoutSessions
            .AsNoTracking()
            .Where(x =>
                x.UserProfileId == profileId.Value
                && (x.Status == WorkoutSessionStatuses.InProgress
                    || x.Status == WorkoutSessionStatuses.Paused))
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.WorkoutPlanName,
                x.WorkoutDayName,
                x.WorkoutDate,
                x.StartedAtUtc
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (existingSession is not null)
        {
            return Results.Conflict(new
            {
                Error = "You already have an unfinished workout session. Complete or cancel it before starting another workout.",
                Code = "UNFINISHED_WORKOUT_SESSION_EXISTS",
                ExistingSession = new
                {
                    WorkoutSessionId = existingSession.Id,
                    existingSession.Status,
                    existingSession.WorkoutPlanName,
                    existingSession.WorkoutDayName,
                    existingSession.WorkoutDate,
                    existingSession.StartedAtUtc
                }
            });
        }

        // Step 15: Create the workout session snapshot.
        var session = new WorkoutSession
        {
            Id = Guid.NewGuid(),

            UserProfileId = profileId.Value,

            MemberWorkoutPlanAssignmentId = assignment.Id,

            WorkoutPlanId = assignment.WorkoutPlanId,

            WorkoutPlanDayId = workoutDay.Id,

            WorkoutPlanName = assignment.WorkoutPlan.Name,

            WorkoutPlanVersionNumber =
                assignment.WorkoutPlan.VersionNumber,

            WorkoutDayName = workoutDay.Name,

            WorkoutDayNumber = workoutDay.DayNumber,

            WorkoutDate = workoutDate,

            TimeZoneId = request.TimeZoneId,

            Status = WorkoutSessionStatuses.InProgress,

            StartedAtUtc = utcNow,

            CompletedAtUtc = null,

            CancelledAtUtc = null,

            PausedAtUtc = null,

            TotalPausedSeconds = 0,

            TotalDurationSeconds = null,

            Notes = WorkoutSessionRequestValidator.NormalizeNotes(
                request.Notes),

            CreatedAtUtc = utcNow,

            UpdatedAtUtc = utcNow
        };

        // Step 16: Create the planned exercise snapshots.
        foreach (var plannedExercise in workoutDay.Exercises
            .OrderBy(x => x.ExerciseOrder))
        {
            var sessionExercise = new WorkoutSessionExercise
            {
                Id = Guid.NewGuid(),

                WorkoutSessionId = session.Id,

                WorkoutSession = session,

                WorkoutPlanExerciseId = plannedExercise.Id,

                ExerciseId = plannedExercise.ExerciseId,

                ExerciseCode = plannedExercise.Exercise.Code,

                ExerciseName = plannedExercise.Exercise.Name,

                MuscleGroup = plannedExercise.Exercise.MuscleGroup,

                Equipment = plannedExercise.Exercise.Equipment,

                ExerciseInstructions =
                    plannedExercise.Exercise.Instructions,

                ExerciseOrder = plannedExercise.ExerciseOrder,

                PlannedSets = plannedExercise.Sets,

                PlannedReps = plannedExercise.Reps,

                PlannedRestSeconds = plannedExercise.RestSeconds,

                PlannedDurationSeconds =
                    plannedExercise.DurationSeconds,

                PlannedNotes = plannedExercise.Notes,

                Status = WorkoutSessionExerciseStatuses.Pending,

                StartedAtUtc = null,

                CompletedAtUtc = null,

                SkippedAtUtc = null,

                Notes = null,

                SkipReason = null,

                CreatedAtUtc = utcNow,

                UpdatedAtUtc = utcNow
            };

            session.Exercises.Add(sessionExercise);
        }

        // Step 17: Persist the workout session and its exercises.
        // The serializable transaction is managed by
        // SerializableTransactionFilter.
        db.WorkoutSessions.Add(session);

        await db.SaveChangesAsync(cancellationToken);

        // Step 18: Generate the workout session detail response.
        var response =
            WorkoutSessionResponseMapper.MapSessionDetailResponse(
                session);

        // Step 19: Return the newly created workout session.
        // SerializableTransactionFilter commits the transaction
        // before the successful HTTP response is executed.
        return Results.Created(
            $"{RoutePrefix}/{session.Id}",
            response);

    }

    private static async Task<IResult> GetActiveWorkoutSessionAsync(
    HttpContext httpContext,
    FitnessPlatformDbContext db,
    CancellationToken cancellationToken)
    {
        // Step 1: Resolve the authenticated user.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // Step 2: Resolve the authenticated member profile.
        var profileId = await GetMemberProfileIdAsync(
            db,
            userId.Value,
            cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // Step 3: Retrieve the member's unfinished workout
        // session, including exercise and set records.
        var session = await db.WorkoutSessions
            .AsNoTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profileId.Value
                    && (x.Status == WorkoutSessionStatuses.InProgress
                        || x.Status == WorkoutSessionStatuses.Paused),
                cancellationToken);

        // Step 4: Return no content when the member
        // does not have an unfinished workout session.
        if (session is null)
        {
            return Results.NoContent();
        }

        // Step 5: Generate the complete workout session response.
        var response =
            WorkoutSessionResponseMapper.MapSessionDetailResponse(
                session);

        // Step 6: Return the active workout session.
        return Results.Ok(response);
    }

    private static async Task<IResult> GetWorkoutSessionByIdAsync(
    Guid sessionId,
    HttpContext httpContext,
    FitnessPlatformDbContext db,
    CancellationToken cancellationToken)
    {
        // Step 1: Resolve the authenticated user.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // Step 2: Validate the requested workout session ID.
        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        // Step 3: Resolve the authenticated member profile.
        var profileId = await GetMemberProfileIdAsync(
            db,
            userId.Value,
            cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // Step 4: Retrieve the requested workout session,
        // restricted to the authenticated member.
        var session = await db.WorkoutSessions
            .AsNoTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.Id == sessionId
                    && x.UserProfileId == profileId.Value,
                cancellationToken);

        // Step 5: Return the same response for missing
        // sessions and sessions owned by another member.
        if (session is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        // Step 6: Generate the complete workout session response.
        var response =
            WorkoutSessionResponseMapper.MapSessionDetailResponse(
                session);

        // Step 7: Return the requested workout session.
        return Results.Ok(response);
    }

    private static async Task<IResult>
    StartWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        // Step 1: Resolve the authenticated user.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // Step 2: Validate the workout session ID.
        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        // Step 3: Validate the session exercise ID.
        if (exerciseId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        // Step 4: Validate the concurrency request.
        var validationError =
            WorkoutSessionRequestValidator.Validate(request);

        if (validationError is not null)
        {
            return Results.BadRequest(new
            {
                Error = validationError,
                Code = "INVALID_ROW_VERSION"
            });
        }

        // Step 5: Decode the supplied RowVersion.
        if (!WorkoutSessionRequestValidator.TryDecodeRowVersion(
            request.RowVersion,
            out var requestedRowVersion))
        {
            return Results.BadRequest(new
            {
                Error = "Invalid workout session RowVersion.",
                Code = "INVALID_ROW_VERSION"
            });
        }

        // Step 6: Resolve the authenticated member profile.
        var profileId = await GetMemberProfileIdAsync(
            db,
            userId.Value,
            cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // Step 7: Retrieve the owned workout session
        // as a tracked entity graph.
        var session = await db.WorkoutSessions
            .AsTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.Id == sessionId
                    && x.UserProfileId == profileId.Value,
                cancellationToken);

        if (session is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        // Step 8: Retrieve the requested session exercise.
        var exercise = session.Exercises
            .SingleOrDefault(x => x.Id == exerciseId);

        if (exercise is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        // Step 9: Reject stale client updates.
        if (!session.RowVersion.SequenceEqual(
            requestedRowVersion))
        {
            return Results.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        // Step 10: Validate the exercise lifecycle transition.
        if (!WorkoutSessionLifecycleValidator.CanStartExercise(
            session.Status,
            exercise.Status))
        {
            if (session.Status !=
                WorkoutSessionStatuses.InProgress)
            {
                return Results.Conflict(new
                {
                    Error = "The workout session must be in progress.",
                    Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
                });
            }

            return Results.Conflict(new
            {
                Error = "Only pending workout exercises can be started.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_PENDING"
            });
        }

        // Step 11: Capture the server-generated UTC timestamp.
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        // Step 12: Apply the exercise lifecycle transition.
        exercise.Status =
            WorkoutSessionExerciseStatuses.InProgress;

        exercise.StartedAtUtc = utcNow;
        exercise.UpdatedAtUtc = utcNow;

        // Step 13: Update the parent workout session.
        session.UpdatedAtUtc = utcNow;

        // Force a parent update even when the timestamp
        // matches the previous value.
        db.Entry(session)
            .Property(x => x.UpdatedAtUtc)
            .IsModified = true;

        // Step 14: Apply optimistic concurrency protection.
        db.Entry(session)
            .Property(x => x.RowVersion)
            .OriginalValue = requestedRowVersion;

        // Step 15: Persist the exercise and parent session
        // changes within the existing serializable transaction.
        await db.SaveChangesAsync(cancellationToken);

        // Step 16: Return the updated session, including
        // the newly generated RowVersion.
        var response =
            WorkoutSessionResponseMapper
                .MapSessionDetailResponse(session);

        return Results.Ok(response);
    }

    private static async Task<IResult> AddWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        AddWorkoutSessionSetRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        var validationError = WorkoutSessionSetValidator.Validate(request);
        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(request.RowVersion)
                is not null ? "INVALID_ROW_VERSION" : "INVALID_WORKOUT_SESSION_SET";
            return Results.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            request.RowVersion, out var requestedRowVersion);

        var profileId = await GetMemberProfileIdAsync(
            db, userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var session = await db.WorkoutSessions
            .AsTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.Id == sessionId && x.UserProfileId == profileId.Value,
                cancellationToken);

        if (session is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises.SingleOrDefault(x => x.Id == exerciseId);
        if (exercise is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return Results.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        if (!WorkoutSessionLifecycleValidator.CanAddSet(session.Status, exercise.Status))
        {
            if (session.Status != WorkoutSessionStatuses.InProgress)
            {
                return Results.Conflict(new
                {
                    Error = "The workout session must be in progress.",
                    Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
                });
            }

            return Results.Conflict(new
            {
                Error = "The workout session exercise must be in progress.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_IN_PROGRESS"
            });
        }

        var lastSetNumber = exercise.Sets
            .Select(x => x.SetNumber)
            .DefaultIfEmpty(0)
            .Max();

        if (lastSetNumber == int.MaxValue)
        {
            return Results.Conflict(new
            {
                Error = "No further set numbers are available for this exercise.",
                Code = "WORKOUT_SESSION_SET_NUMBER_LIMIT"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        db.WorkoutSessionSets.Add(new WorkoutSessionSet
        {
            WorkoutSessionExercise = exercise,
            WorkoutSessionExerciseId = exercise.Id,
            SetNumber = lastSetNumber + 1,
            SetType = request.SetType,
            ActualReps = request.ActualReps,
            ActualWeightKg = request.ActualWeightKg,
            ActualDurationSeconds = request.ActualDurationSeconds,
            ActualDistanceMeters = request.ActualDistanceMeters,
            ActualRestSeconds = request.ActualRestSeconds,
            Rpe = request.Rpe,
            Status = WorkoutSessionSetStatuses.Pending,
            Notes = WorkoutSessionRequestValidator.NormalizeNotes(request.Notes),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        });

        await SaveWorkoutSessionChangeAsync(db, session, requestedRowVersion, utcNow, cancellationToken);

        return Results.Created(
            $"{RoutePrefix}/{session.Id}",
            WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static Task<IResult> UpdateWorkoutSessionNotesAsync(
        Guid sessionId,
        UpdateWorkoutSessionNotesRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanUpdateSessionNotes(session.Status))
                {
                    return SessionTransitionConflict("Only in-progress workout sessions can have their notes updated.");
                }

                session.Notes = WorkoutSessionRequestValidator.NormalizeNotes(request.Notes);
                return null;
            });
    }


    private static Task<IResult> PauseWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanPauseSession(session.Status))
                {
                    return SessionTransitionConflict("Only in-progress workout sessions can be paused.");
                }

                session.Status = WorkoutSessionStatuses.Paused;
                session.PausedAtUtc = utcNow;
                return null;
            });
    }


    private static Task<IResult> ResumeWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanResumeSession(session.Status))
                {
                    return SessionTransitionConflict("Only paused workout sessions can be resumed.");
                }

                ClosePause(session, utcNow);
                session.Status = WorkoutSessionStatuses.InProgress;
                return null;
            });
    }


    private static Task<IResult> CompleteWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCompleteSession(session.Status))
                {
                    return SessionTransitionConflict("Only in-progress workout sessions can be completed.");
                }

                if (session.Exercises.Any(x => WorkoutSessionExerciseStatuses.IsUnfinished(x.Status))
                    || !session.Exercises.Any(x => x.Status == WorkoutSessionExerciseStatuses.Completed))
                {
                    return Results.Conflict(new
                    {
                        Error = "Complete at least one exercise and resolve all unfinished exercises before completing the session.",
                        Code = "WORKOUT_SESSION_EXERCISES_UNFINISHED"
                    });
                }

                session.Status = WorkoutSessionStatuses.Completed;
                session.CompletedAtUtc = utcNow;
                session.TotalDurationSeconds = GetActiveDurationSeconds(session, utcNow);
                return null;
            });
    }


    private static Task<IResult> CancelWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCancelSession(session.Status))
                {
                    return SessionTransitionConflict("Only unfinished workout sessions can be cancelled.");
                }

                ClosePause(session, utcNow);
                session.Status = WorkoutSessionStatuses.Cancelled;
                session.CancelledAtUtc = utcNow;
                session.TotalDurationSeconds = GetActiveDurationSeconds(session, utcNow);
                return null;
            });
    }


    private static async Task<IResult> ChangeWorkoutSessionAsync(
        Guid sessionId,
        string rowVersion,
        string? validationError,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        Func<WorkoutSession, DateTime, IResult?> applyChange)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(rowVersion)
                is not null ? "INVALID_ROW_VERSION" : "INVALID_WORKOUT_SESSION_NOTES";
            return Results.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            rowVersion, out var requestedRowVersion);

        var profileId = await GetMemberProfileIdAsync(
            db, userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var session = await db.WorkoutSessions
            .AsTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.Id == sessionId && x.UserProfileId == profileId.Value,
                cancellationToken);

        if (session is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return Results.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var error = applyChange(session, utcNow);
        if (error is not null)
        {
            return error;
        }

        await SaveWorkoutSessionChangeAsync(db, session, requestedRowVersion, utcNow, cancellationToken);
        return Results.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static IResult SessionTransitionConflict(string error)
    {
        return Results.Conflict(new { Error = error, Code = "WORKOUT_SESSION_INVALID_STATUS" });
    }

    private static void ClosePause(WorkoutSession session, DateTime utcNow)
    {
        if (session.PausedAtUtc is DateTime pausedAtUtc)
        {
            var pausedSeconds = Math.Max(0, (utcNow - pausedAtUtc).TotalSeconds);
            session.TotalPausedSeconds = (int)Math.Min(int.MaxValue, session.TotalPausedSeconds + pausedSeconds);
            session.PausedAtUtc = null;
        }
    }

    private static int GetActiveDurationSeconds(WorkoutSession session, DateTime utcNow)
    {
        var elapsedSeconds = (utcNow - session.StartedAtUtc).TotalSeconds;
        return (int)Math.Clamp(elapsedSeconds - session.TotalPausedSeconds, 0, int.MaxValue);
    }


    private static Task<IResult> UpdateWorkoutSessionExerciseNotesAsync(
        Guid sessionId,
        Guid exerciseId,
        UpdateWorkoutSessionExerciseNotesRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_WORKOUT_SESSION_EXERCISE_NOTES", httpContext, db, timeProvider, cancellationToken,
            (session, exercise, _) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanUpdateExerciseNotes(session.Status, exercise.Status))
                {
                    return ExerciseLifecycleConflict(session, "Notes can only be updated on pending or in-progress workout exercises.",
                        "WORKOUT_SESSION_EXERCISE_NOT_EDITABLE");
                }

                exercise.Notes = WorkoutSessionRequestValidator.NormalizeNotes(request.Notes);
                return null;
            });
    }


    private static Task<IResult> CompleteWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_ROW_VERSION", httpContext, db, timeProvider, cancellationToken,
            (session, exercise, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCompleteExercise(session.Status, exercise.Status))
                {
                    return ExerciseLifecycleConflict(session, "Only in-progress exercises can be completed.",
                        "WORKOUT_SESSION_EXERCISE_NOT_IN_PROGRESS");
                }

                if (exercise.Sets.Any(x => x.Status == WorkoutSessionSetStatuses.Pending)
                    || !exercise.Sets.Any(x => x.Status == WorkoutSessionSetStatuses.Completed))
                {
                    return Results.Conflict(new
                    {
                        Error = "Complete at least one set and resolve all pending sets before completing the exercise.",
                        Code = "WORKOUT_SESSION_EXERCISE_SETS_UNFINISHED"
                    });
                }

                exercise.Status = WorkoutSessionExerciseStatuses.Completed;
                exercise.CompletedAtUtc = utcNow;
                return null;
            });
    }


    private static Task<IResult> SkipWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        SkipWorkoutSessionExerciseRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_WORKOUT_SESSION_EXERCISE_SKIP_REASON", httpContext, db, timeProvider, cancellationToken,
            (session, exercise, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanSkipExercise(session.Status, exercise.Status))
                {
                    return ExerciseLifecycleConflict(session, "Only pending or in-progress exercises can be skipped.",
                        "WORKOUT_SESSION_EXERCISE_NOT_EDITABLE");
                }

                foreach (var set in exercise.Sets.Where(x => x.Status == WorkoutSessionSetStatuses.Pending))
                {
                    set.Status = WorkoutSessionSetStatuses.Skipped;
                    set.SkippedAtUtc = utcNow;
                    set.UpdatedAtUtc = utcNow;
                }

                exercise.Status = WorkoutSessionExerciseStatuses.Skipped;
                exercise.SkippedAtUtc = utcNow;
                exercise.SkipReason = WorkoutSessionRequestValidator.NormalizeNotes(request.SkipReason);
                return null;
            });
    }


    private static async Task<IResult> ChangeWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        string rowVersion,
        string? validationError,
        string invalidRequestCode,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        Func<WorkoutSession, WorkoutSessionExercise, DateTime, IResult?> applyChange)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(rowVersion)
                is not null ? "INVALID_ROW_VERSION" : invalidRequestCode;
            return Results.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            rowVersion, out var requestedRowVersion);

        var profileId = await GetMemberProfileIdAsync(
            db, userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var session = await db.WorkoutSessions
            .AsTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.Id == sessionId && x.UserProfileId == profileId.Value,
                cancellationToken);

        if (session is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises.SingleOrDefault(x => x.Id == exerciseId);
        if (exercise is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return Results.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var error = applyChange(session, exercise, utcNow);
        if (error is not null)
        {
            return error;
        }

        exercise.UpdatedAtUtc = utcNow;
        await SaveWorkoutSessionChangeAsync(db, session, requestedRowVersion, utcNow, cancellationToken);
        return Results.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static IResult ExerciseLifecycleConflict(WorkoutSession session, string error, string code)
    {
        if (session.Status != WorkoutSessionStatuses.InProgress)
        {
            return Results.Conflict(new
            {
                Error = "The workout session must be in progress.",
                Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
            });
        }

        return Results.Conflict(new { Error = error, Code = code });
    }


    private static Task<IResult> UpdateWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        UpdateWorkoutSessionSetRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionSetValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, exercise, set, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanUpdateSet(session.Status, exercise.Status, set.Status))
                {
                    return Results.Conflict(new
                    {
                        Error = "Only pending or completed workout session sets can be updated.",
                        Code = "WORKOUT_SESSION_SET_NOT_EDITABLE"
                    });
                }

                if (set.Status == WorkoutSessionSetStatuses.Completed)
                {
                    var performanceError = WorkoutSessionSetValidator.ValidateCompletedPerformance(
                        request.ActualReps, request.ActualDurationSeconds, request.ActualDistanceMeters);

                    if (performanceError is not null)
                    {
                        return Results.BadRequest(new
                        {
                            Error = performanceError,
                            Code = "INVALID_WORKOUT_SESSION_SET"
                        });
                    }
                }

                set.SetType = request.SetType;
                set.ActualReps = request.ActualReps;
                set.ActualWeightKg = request.ActualWeightKg;
                set.ActualDurationSeconds = request.ActualDurationSeconds;
                set.ActualDistanceMeters = request.ActualDistanceMeters;
                set.ActualRestSeconds = request.ActualRestSeconds;
                set.Rpe = request.Rpe;
                set.Notes = WorkoutSessionRequestValidator.NormalizeNotes(request.Notes);
                set.UpdatedAtUtc = utcNow;
                return null;
            });
    }

    private static Task<IResult> CompleteWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        CompleteWorkoutSessionSetRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionSetValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, exercise, set, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCompleteSet(session.Status, exercise.Status, set.Status))
                {
                    return Results.Conflict(new
                    {
                        Error = "Only pending workout session sets can be completed.",
                        Code = "WORKOUT_SESSION_SET_NOT_PENDING"
                    });
                }

                set.ActualReps = request.ActualReps;
                set.ActualWeightKg = request.ActualWeightKg;
                set.ActualDurationSeconds = request.ActualDurationSeconds;
                set.ActualDistanceMeters = request.ActualDistanceMeters;
                set.ActualRestSeconds = request.ActualRestSeconds;
                set.Rpe = request.Rpe;
                set.Notes = WorkoutSessionRequestValidator.NormalizeNotes(request.Notes);
                set.Status = WorkoutSessionSetStatuses.Completed;
                set.CompletedAtUtc = utcNow;
                set.UpdatedAtUtc = utcNow;
                return null;
            });
    }

    private static Task<IResult> SkipWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        SkipWorkoutSessionSetRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, exercise, set, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanSkipSet(session.Status, exercise.Status, set.Status))
                {
                    return Results.Conflict(new
                    {
                        Error = "Only pending workout session sets can be skipped.",
                        Code = "WORKOUT_SESSION_SET_NOT_PENDING"
                    });
                }

                if (request.Notes is not null)
                {
                    set.Notes = WorkoutSessionRequestValidator.NormalizeNotes(request.Notes);
                }

                set.Status = WorkoutSessionSetStatuses.Skipped;
                set.SkippedAtUtc = utcNow;
                set.UpdatedAtUtc = utcNow;
                return null;
            });
    }

    private static Task<IResult> DeleteWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        [FromBody] WorkoutSessionConcurrencyRequest request,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionRequestValidator.Validate(request),
            httpContext, db, timeProvider, cancellationToken,
            (session, exercise, set, _) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanDeleteSet(session.Status, exercise.Status, set.Status))
                {
                    return Results.Conflict(new
                    {
                        Error = "Only pending workout session sets can be deleted.",
                        Code = "WORKOUT_SESSION_SET_NOT_PENDING"
                    });
                }

                db.WorkoutSessionSets.Remove(set);
                exercise.Sets.Remove(set);
                return null;
            });
    }

    private static async Task<IResult> ChangeWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        string rowVersion,
        string? validationError,
        HttpContext httpContext,
        FitnessPlatformDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        Func<WorkoutSession, WorkoutSessionExercise, WorkoutSessionSet, DateTime, IResult?> applyChange)
    {
        var userId = GetAuthenticatedUserId(httpContext);
        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        if (setId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "Workout session set ID is required.",
                Code = "INVALID_WORKOUT_SESSION_SET_ID"
            });
        }

        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(rowVersion)
                is not null ? "INVALID_ROW_VERSION" : "INVALID_WORKOUT_SESSION_SET";
            return Results.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            rowVersion, out var requestedRowVersion);

        var profileId = await GetMemberProfileIdAsync(
            db, userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return Results.NotFound(new { Error = "Member profile not found." });
        }

        var session = await db.WorkoutSessions
            .AsTracking()
            .AsSingleQuery()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Sets)
            .SingleOrDefaultAsync(
                x => x.Id == sessionId && x.UserProfileId == profileId.Value,
                cancellationToken);

        if (session is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises.SingleOrDefault(x => x.Id == exerciseId);
        if (exercise is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        var set = exercise.Sets.SingleOrDefault(x => x.Id == setId);
        if (set is null)
        {
            return Results.NotFound(new
            {
                Error = "Workout session set not found.",
                Code = "WORKOUT_SESSION_SET_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return Results.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        if (!WorkoutSessionLifecycleValidator.CanAddSet(session.Status, exercise.Status))
        {
            if (session.Status != WorkoutSessionStatuses.InProgress)
            {
                return Results.Conflict(new
                {
                    Error = "The workout session must be in progress.",
                    Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
                });
            }

            return Results.Conflict(new
            {
                Error = "The workout session exercise must be in progress.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_IN_PROGRESS"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var error = applyChange(session, exercise, set, utcNow);
        if (error is not null)
        {
            return error;
        }

        await SaveWorkoutSessionChangeAsync(db, session, requestedRowVersion, utcNow, cancellationToken);

        return Results.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static async Task SaveWorkoutSessionChangeAsync(
        FitnessPlatformDbContext db,
        WorkoutSession session,
        byte[] requestedRowVersion,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        session.UpdatedAtUtc = utcNow;

        // Force SQL Server to regenerate the session rowversion even when the clock is unchanged.
        var sessionEntry = db.Entry(session);
        sessionEntry.Property(x => x.UpdatedAtUtc).IsModified = true;
        sessionEntry.Property(x => x.RowVersion).OriginalValue = requestedRowVersion;

        await db.SaveChangesAsync(cancellationToken);
    }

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

    private static async Task<Guid?> GetMemberProfileIdAsync(
        FitnessPlatformDbContext db,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await db.UserProfiles
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
