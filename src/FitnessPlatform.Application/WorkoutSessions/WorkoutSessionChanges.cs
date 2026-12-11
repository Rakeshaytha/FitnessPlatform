using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutSessions;

public sealed partial class WorkoutSessionChanges(IWorkoutSessionChangeStore store, TimeProvider timeProvider)
{
    public async Task<WorkoutSessionChangeResult> StartWorkoutSessionAsync(
        StartWorkoutSessionRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {

        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        var validationError =
            WorkoutSessionRequestValidator.Validate(request);

        if (validationError is not null)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = validationError
            });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var assignment = await store.FindOwnedAssignmentAsync(profileId.Value, request.MemberWorkoutPlanAssignmentId, cancellationToken);

        if (assignment is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout plan assignment not found.",
                Code = "WORKOUT_ASSIGNMENT_NOT_FOUND"
            });
        }

        if (assignment.Status is not ("Active" or "Saved"))
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "Only active or saved workout plans can be used to start a workout.",
                Code = "WORKOUT_ASSIGNMENT_NOT_ACTIVE"
            });
        }

        TimeZoneInfo timeZone;

        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(
                request.TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Invalid or unsupported time zone ID.",
                Code = "INVALID_TIME_ZONE"
            });
        }
        catch (InvalidTimeZoneException)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Invalid time zone configuration.",
                Code = "INVALID_TIME_ZONE"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var localDateTime = TimeZoneInfo.ConvertTimeFromUtc(
            utcNow,
            timeZone);

        var workoutDate = DateOnly.FromDateTime(
            localDateTime);

        if (workoutDate < assignment.StartDate)
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The workout plan assignment has not started yet.",
                Code = "WORKOUT_ASSIGNMENT_NOT_STARTED"
            });
        }

        if (assignment.EndDate.HasValue
            && workoutDate > assignment.EndDate.Value)
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The workout plan assignment has expired.",
                Code = "WORKOUT_ASSIGNMENT_EXPIRED"
            });
        }

        var workoutDay = await store.FindAssignedDayAsync(assignment.WorkoutPlanId, request.WorkoutPlanDayId, cancellationToken);

        if (workoutDay is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "The requested workout day was not found in your assigned workout plan.",
                Code = "WORKOUT_DAY_NOT_FOUND"
            });
        }

        if (workoutDay.IsRestDay)
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "A workout session cannot be started for a rest day.",
                Code = "WORKOUT_DAY_IS_REST_DAY"
            });
        }

        if (workoutDay.Exercises.Count == 0)
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The requested workout day does not contain any exercises.",
                Code = "WORKOUT_DAY_HAS_NO_EXERCISES"
            });
        }

        var existingSession = await store.FindUnfinishedSessionAsync(profileId.Value, cancellationToken);

        if (existingSession is not null)
        {
            return WorkoutSessionChangeResult.Conflict(new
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

        var session = CreateSessionSnapshot(Guid.NewGuid(), profileId.Value, assignment, workoutDay, workoutDate,
            request.TimeZoneId, utcNow, request.AllowIndependentExercises, request.Notes);

        await store.AddSessionAsync(session, cancellationToken);

        var plannedById = workoutDay.Exercises.ToDictionary(item => item.Id);
        foreach (var exercise in session.Exercises)
        {
            if (exercise.WorkoutPlanExerciseId is Guid plannedId)
                exercise.Exercise = plannedById[plannedId].Exercise;
        }

        var response =
            WorkoutSessionResponseMapper.MapSessionDetailResponse(
                session);

        return WorkoutSessionChangeResult.Created(
            session.Id,
            response);

    }

    public async Task<WorkoutSessionChangeResult> GetActiveWorkoutSessionAsync(
    Guid? userId,
    CancellationToken cancellationToken)
    {

        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var session = await store.ReadActiveSessionAsync(profileId.Value, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NoContent();
        }

        var response =
            WorkoutSessionResponseMapper.MapSessionDetailResponse(
                session);

        return WorkoutSessionChangeResult.Ok(response);
    }

    public async Task<WorkoutSessionChangeResult> GetWorkoutSessionByIdAsync(
    Guid sessionId,
    Guid? userId,
    CancellationToken cancellationToken)
    {

        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var session = await store.ReadOwnedSessionAsync(profileId.Value, sessionId, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var response =
            WorkoutSessionResponseMapper.MapSessionDetailResponse(
                session);

        return WorkoutSessionChangeResult.Ok(response);
    }

    public async Task<WorkoutSessionChangeResult> StartWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {

        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        var validationError =
            WorkoutSessionRequestValidator.Validate(request);

        if (validationError is not null)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = validationError,
                Code = "INVALID_ROW_VERSION"
            });
        }

        if (!WorkoutSessionRequestValidator.TryDecodeRowVersion(
            request.RowVersion,
            out var requestedRowVersion))
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Invalid workout session RowVersion.",
                Code = "INVALID_ROW_VERSION"
            });
        }

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var session = await store.FindSessionForChangeAsync(profileId.Value, sessionId, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises
            .SingleOrDefault(x => x.Id == exerciseId);

        if (exercise is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(
            requestedRowVersion))
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        if (!WorkoutSessionLifecycleValidator.CanStartExercise(
            session.Status,
            exercise.Status))
        {
            if (session.Status !=
                WorkoutSessionStatuses.InProgress)
            {
                return WorkoutSessionChangeResult.Conflict(new
                {
                    Error = "The workout session must be in progress.",
                    Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
                });
            }

            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "Only pending workout exercises can be started.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_PENDING"
            });
        }

        if (!session.AllowFreestyle && !request.AllowIndependentExercises &&
            session.Exercises.Any(item => item.Status == WorkoutSessionExerciseStatuses.InProgress))
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "Finish or skip the current exercise before starting another.",
                Code = "WORKOUT_SESSION_EXERCISE_ALREADY_IN_PROGRESS"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        exercise.Status =
            WorkoutSessionExerciseStatuses.InProgress;

        exercise.StartedAtUtc = utcNow;
        exercise.UpdatedAtUtc = utcNow;
        session.AllowFreestyle |= request.AllowIndependentExercises;

        session.UpdatedAtUtc = utcNow;

        await store.SaveChangeAsync(session, requestedRowVersion, utcNow, cancellationToken);

        var response =
            WorkoutSessionResponseMapper
                .MapSessionDetailResponse(session);

        return WorkoutSessionChangeResult.Ok(response);
    }

    public async Task<WorkoutSessionChangeResult> AddWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        AddWorkoutSessionSetRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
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
            return WorkoutSessionChangeResult.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            request.RowVersion, out var requestedRowVersion);

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var session = await store.FindSessionForChangeAsync(profileId.Value, sessionId, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises.SingleOrDefault(x => x.Id == exerciseId);
        if (exercise is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        if (!WorkoutSessionLifecycleValidator.CanAddSet(session.Status, exercise.Status))
        {
            if (session.Status != WorkoutSessionStatuses.InProgress)
            {
                return WorkoutSessionChangeResult.Conflict(new
                {
                    Error = "The workout session must be in progress.",
                    Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
                });
            }

            return WorkoutSessionChangeResult.Conflict(new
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
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "No further set numbers are available for this exercise.",
                Code = "WORKOUT_SESSION_SET_NUMBER_LIMIT"
            });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        store.AddSet(new WorkoutSessionSet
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

        await store.SaveChangeAsync(session, requestedRowVersion, utcNow, cancellationToken);

        return WorkoutSessionChangeResult.Created(
            session.Id,
            WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    public Task<WorkoutSessionChangeResult> UpdateWorkoutSessionNotesAsync(
        Guid sessionId,
        UpdateWorkoutSessionNotesRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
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

    public Task<WorkoutSessionChangeResult> PauseWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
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

    public Task<WorkoutSessionChangeResult> ResumeWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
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

    public Task<WorkoutSessionChangeResult> CompleteWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCompleteSession(session.Status))
                {
                    return SessionTransitionConflict("Only in-progress workout sessions can be completed.");
                }

                var unfinished = session.Exercises.Where(x => WorkoutSessionExerciseStatuses.IsUnfinished(x.Status)).ToArray();
                var hasCompletedExercise = session.Exercises.Any(x => x.Status == WorkoutSessionExerciseStatuses.Completed);
                var hasLoggedSets = unfinished.Any(x => x.Sets.Any(set => set.Status == WorkoutSessionSetStatuses.Completed));
                if ((!request.FinishUnfinishedExercises && unfinished.Length > 0) ||
                    (!hasCompletedExercise && !(request.FinishUnfinishedExercises && hasLoggedSets)))
                {
                    return WorkoutSessionChangeResult.Conflict(new
                    {
                        Error = "Complete at least one exercise and resolve all unfinished exercises before completing the session.",
                        Code = "WORKOUT_SESSION_EXERCISES_UNFINISHED"
                    });
                }

                // A confirmed finish retains recorded sets and closes unfinished work in one transaction.
                foreach (var exercise in unfinished)
                {
                    foreach (var set in exercise.Sets.Where(set => set.Status == WorkoutSessionSetStatuses.Pending))
                    {
                        set.Status = WorkoutSessionSetStatuses.Skipped;
                        set.SkippedAtUtc = set.UpdatedAtUtc = utcNow;
                    }

                    if (exercise.Sets.Any(set => set.Status == WorkoutSessionSetStatuses.Completed))
                    {
                        exercise.Status = WorkoutSessionExerciseStatuses.Completed;
                        exercise.CompletedAtUtc = utcNow;
                    }
                    else
                    {
                        exercise.Status = WorkoutSessionExerciseStatuses.Skipped;
                        exercise.SkippedAtUtc = utcNow;
                    }
                    exercise.UpdatedAtUtc = utcNow;
                }

                session.Status = WorkoutSessionStatuses.Completed;
                session.CompletedAtUtc = utcNow;
                session.TotalDurationSeconds = GetActiveDurationSeconds(session, utcNow);
                return null;
            });
    }

    public Task<WorkoutSessionChangeResult> CancelWorkoutSessionAsync(
        Guid sessionId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionAsync(
            sessionId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
            (session, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCancelSession(session.Status))
                {
                    return SessionTransitionConflict("Only unfinished workout sessions can be cancelled.");
                }

                ClosePause(session, utcNow);
                foreach (var exercise in session.Exercises)
                    exercise.ImportedWorkoutId = null;
                session.Status = WorkoutSessionStatuses.Cancelled;
                session.CancelledAtUtc = utcNow;
                session.TotalDurationSeconds = GetActiveDurationSeconds(session, utcNow);
                return null;
            });
    }

    private async Task<WorkoutSessionChangeResult> ChangeWorkoutSessionAsync(
        Guid sessionId,
        string rowVersion,
        string? validationError,
        Guid? userId,
        CancellationToken cancellationToken,
        Func<WorkoutSession, DateTime, WorkoutSessionChangeResult?> applyChange)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(rowVersion)
                is not null ? "INVALID_ROW_VERSION" : "INVALID_WORKOUT_SESSION_NOTES";
            return WorkoutSessionChangeResult.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            rowVersion, out var requestedRowVersion);

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var session = await store.FindSessionForChangeAsync(profileId.Value, sessionId, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return WorkoutSessionChangeResult.Conflict(new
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

        await store.SaveChangeAsync(session, requestedRowVersion, utcNow, cancellationToken);
        return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static WorkoutSessionChangeResult SessionTransitionConflict(string error)
    {
        return WorkoutSessionChangeResult.Conflict(new { Error = error, Code = "WORKOUT_SESSION_INVALID_STATUS" });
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

    public Task<WorkoutSessionChangeResult> UpdateWorkoutSessionExerciseNotesAsync(
        Guid sessionId,
        Guid exerciseId,
        UpdateWorkoutSessionExerciseNotesRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_WORKOUT_SESSION_EXERCISE_NOTES", userId, cancellationToken,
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

    public Task<WorkoutSessionChangeResult> CompleteWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_ROW_VERSION", userId, cancellationToken,
            (session, exercise, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCompleteExercise(session.Status, exercise.Status))
                {
                    return ExerciseLifecycleConflict(session, "Only in-progress exercises can be completed.",
                        "WORKOUT_SESSION_EXERCISE_NOT_IN_PROGRESS");
                }

                var hasCompletedSet = exercise.Sets.Any(x => x.Status == WorkoutSessionSetStatuses.Completed);
                if (request.SkipPendingSets && hasCompletedSet)
                {
                    foreach (var pendingSet in exercise.Sets.Where(x => x.Status == WorkoutSessionSetStatuses.Pending))
                    {
                        pendingSet.Status = WorkoutSessionSetStatuses.Skipped;
                        pendingSet.SkippedAtUtc = utcNow;
                        pendingSet.UpdatedAtUtc = utcNow;
                    }
                }

                if (exercise.Sets.Any(x => x.Status == WorkoutSessionSetStatuses.Pending)
                    || !hasCompletedSet)
                {
                    return WorkoutSessionChangeResult.Conflict(new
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

    public Task<WorkoutSessionChangeResult> ReopenWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_ROW_VERSION", userId, cancellationToken,
            (session, exercise, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanReopenExercise(session.Status, exercise.Status))
                {
                    return ExerciseLifecycleConflict(session, "Only completed exercises can be reopened.",
                        "WORKOUT_SESSION_EXERCISE_NOT_COMPLETED");
                }

                if (exercise.ImportedWorkoutId is not null)
                {
                    return WorkoutSessionChangeResult.Conflict(new
                    {
                        Error = "Synced wearable workouts cannot be reopened for manual set editing.",
                        Code = "WORKOUT_SESSION_EXERCISE_NOT_EDITABLE"
                    });
                }

                if (!session.AllowFreestyle && !request.AllowIndependentExercises &&
                    session.Exercises.Any(item => item.Id != exercise.Id && item.Status == WorkoutSessionExerciseStatuses.InProgress))
                {
                    return WorkoutSessionChangeResult.Conflict(new
                    {
                        Error = "Finish or skip the current exercise before editing another.",
                        Code = "WORKOUT_SESSION_EXERCISE_ALREADY_IN_PROGRESS"
                    });
                }

                exercise.Status = WorkoutSessionExerciseStatuses.InProgress;
                exercise.CompletedAtUtc = null;
                exercise.StartedAtUtc ??= utcNow;
                session.AllowFreestyle |= request.AllowIndependentExercises;
                return null;
            });
    }

    public Task<WorkoutSessionChangeResult> SkipWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        SkipWorkoutSessionExerciseRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionExerciseAsync(
            sessionId, exerciseId, request.RowVersion, WorkoutSessionRequestValidator.Validate(request),
            "INVALID_WORKOUT_SESSION_EXERCISE_SKIP_REASON", userId, cancellationToken,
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

    private async Task<WorkoutSessionChangeResult> ChangeWorkoutSessionExerciseAsync(
        Guid sessionId,
        Guid exerciseId,
        string rowVersion,
        string? validationError,
        string invalidRequestCode,
        Guid? userId,
        CancellationToken cancellationToken,
        Func<WorkoutSession, WorkoutSessionExercise, DateTime, WorkoutSessionChangeResult?> applyChange)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(rowVersion)
                is not null ? "INVALID_ROW_VERSION" : invalidRequestCode;
            return WorkoutSessionChangeResult.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            rowVersion, out var requestedRowVersion);

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var session = await store.FindSessionForChangeAsync(profileId.Value, sessionId, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises.SingleOrDefault(x => x.Id == exerciseId);
        if (exercise is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return WorkoutSessionChangeResult.Conflict(new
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
        await store.SaveChangeAsync(session, requestedRowVersion, utcNow, cancellationToken);
        return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }

    private static WorkoutSessionChangeResult ExerciseLifecycleConflict(WorkoutSession session, string error, string code)
    {
        if (session.Status != WorkoutSessionStatuses.InProgress)
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The workout session must be in progress.",
                Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
            });
        }

        return WorkoutSessionChangeResult.Conflict(new { Error = error, Code = code });
    }

    public Task<WorkoutSessionChangeResult> UpdateWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        UpdateWorkoutSessionSetRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionSetValidator.Validate(request),
            userId, cancellationToken,
            (session, exercise, set, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanUpdateSet(session.Status, exercise.Status, set.Status))
                {
                    return WorkoutSessionChangeResult.Conflict(new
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
                        return WorkoutSessionChangeResult.BadRequest(new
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

    public Task<WorkoutSessionChangeResult> CorrectCompletedSetDurationAsync(
        Guid sessionId, Guid exerciseId, Guid setId, CorrectCompletedSetDurationRequest request,
        Guid? userId, CancellationToken cancellationToken)
    {
        var validation = request.DurationSeconds is < 1 or > 86400
            ? "Enter a duration between 1 and 86400 seconds."
            : WorkoutSessionRequestValidator.ValidateRowVersion(request.RowVersion);
        return ChangeWorkoutSessionSetAsync(sessionId, exerciseId, setId, request.RowVersion, validation,
            userId, cancellationToken, (session, exercise, set, utcNow) =>
            {
                if (session.Status != WorkoutSessionStatuses.Completed ||
                    exercise.Status != WorkoutSessionExerciseStatuses.Completed || set.Status != WorkoutSessionSetStatuses.Completed)
                    return WorkoutSessionChangeResult.Conflict(new { Error = "Only completed workouts and sets can be corrected here.", Code = "WORKOUT_SESSION_SET_NOT_EDITABLE" });

                if (exercise.ImportedWorkoutId is not null)
                    return WorkoutSessionChangeResult.Conflict(new { Error = "Update the workout in the source app and sync it again." });

                set.ActualDurationSeconds = request.DurationSeconds;
                set.UpdatedAtUtc = utcNow;
                if (session.WorkoutPlanId is null)
                    session.TotalDurationSeconds = session.Exercises.SelectMany(item => item.Sets)
                        .Where(item => item.Status == WorkoutSessionSetStatuses.Completed).Sum(item => item.ActualDurationSeconds ?? 0);

                return null;
            }, allowCompletedSession: true);
    }

    public Task<WorkoutSessionChangeResult> CompleteWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        CompleteWorkoutSessionSetRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionSetValidator.Validate(request),
            userId, cancellationToken,
            (session, exercise, set, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanCompleteSet(session.Status, exercise.Status, set.Status))
                {
                    return WorkoutSessionChangeResult.Conflict(new
                    {
                        Error = "Only pending workout session sets can be completed.",
                        Code = "WORKOUT_SESSION_SET_NOT_PENDING"
                    });
                }

                if (exercise.Exercise?.TrackingMode is { } trackingMode)
                {
                    var mode = ExerciseLoggingDefaults.ResolveMode(exercise.ExerciseName, exercise.Exercise.ExerciseType,
                        exercise.Equipment, trackingMode);
                    if (mode.ValidateSet(request.ActualReps, request.ActualWeightKg, request.ActualDurationSeconds) is { } error)
                        return WorkoutSessionChangeResult.BadRequest(new { Error = error, Code = "INVALID_WORKOUT_SESSION_SET" });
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

    public Task<WorkoutSessionChangeResult> SkipWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        SkipWorkoutSessionSetRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
            (session, exercise, set, utcNow) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanSkipSet(session.Status, exercise.Status, set.Status))
                {
                    return WorkoutSessionChangeResult.Conflict(new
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

    public Task<WorkoutSessionChangeResult> DeleteWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        WorkoutSessionConcurrencyRequest request,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        return ChangeWorkoutSessionSetAsync(
            sessionId, exerciseId, setId, request.RowVersion,
            WorkoutSessionRequestValidator.Validate(request),
            userId, cancellationToken,
            (session, exercise, set, _) =>
            {
                if (!WorkoutSessionLifecycleValidator.CanDeleteSet(session.Status, exercise.Status, set.Status))
                {
                    return WorkoutSessionChangeResult.Conflict(new
                    {
                        Error = "Only pending workout session sets can be deleted.",
                        Code = "WORKOUT_SESSION_SET_NOT_PENDING"
                    });
                }

                store.RemoveSet(set);
                exercise.Sets.Remove(set);
                return null;
            });
    }

    private async Task<WorkoutSessionChangeResult> ChangeWorkoutSessionSetAsync(
        Guid sessionId,
        Guid exerciseId,
        Guid setId,
        string rowVersion,
        string? validationError,
        Guid? userId,
        CancellationToken cancellationToken,
        Func<WorkoutSession, WorkoutSessionExercise, WorkoutSessionSet, DateTime, WorkoutSessionChangeResult?> applyChange, bool allowCompletedSession = false)
    {
        if (!userId.HasValue)
        {
            return WorkoutSessionChangeResult.Unauthorized();
        }

        if (sessionId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session ID is required.",
                Code = "INVALID_WORKOUT_SESSION_ID"
            });
        }

        if (exerciseId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session exercise ID is required.",
                Code = "INVALID_WORKOUT_SESSION_EXERCISE_ID"
            });
        }

        if (setId == Guid.Empty)
        {
            return WorkoutSessionChangeResult.BadRequest(new
            {
                Error = "Workout session set ID is required.",
                Code = "INVALID_WORKOUT_SESSION_SET_ID"
            });
        }

        if (validationError is not null)
        {
            var code = WorkoutSessionRequestValidator.ValidateRowVersion(rowVersion)
                is not null ? "INVALID_ROW_VERSION" : "INVALID_WORKOUT_SESSION_SET";
            return WorkoutSessionChangeResult.BadRequest(new { Error = validationError, Code = code });
        }

        WorkoutSessionRequestValidator.TryDecodeRowVersion(
            rowVersion, out var requestedRowVersion);

        var profileId = await store.GetMemberProfileIdAsync(userId.Value, cancellationToken);

        if (!profileId.HasValue)
        {
            return WorkoutSessionChangeResult.NotFound(new { Error = "Member profile not found." });
        }

        var session = await store.FindSessionForChangeAsync(profileId.Value, sessionId, cancellationToken);

        if (session is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session not found.",
                Code = "WORKOUT_SESSION_NOT_FOUND"
            });
        }

        var exercise = session.Exercises.SingleOrDefault(x => x.Id == exerciseId);
        if (exercise is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session exercise not found.",
                Code = "WORKOUT_SESSION_EXERCISE_NOT_FOUND"
            });
        }

        var set = exercise.Sets.SingleOrDefault(x => x.Id == setId);
        if (set is null)
        {
            return WorkoutSessionChangeResult.NotFound(new
            {
                Error = "Workout session set not found.",
                Code = "WORKOUT_SESSION_SET_NOT_FOUND"
            });
        }

        if (!session.RowVersion.SequenceEqual(requestedRowVersion))
        {
            return WorkoutSessionChangeResult.Conflict(new
            {
                Error = "The workout session has changed. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }

        var completedCorrection = allowCompletedSession && session.Status == WorkoutSessionStatuses.Completed;
        if (!completedCorrection && !WorkoutSessionLifecycleValidator.CanAddSet(session.Status, exercise.Status))
        {
            if (session.Status != WorkoutSessionStatuses.InProgress)
            {
                return WorkoutSessionChangeResult.Conflict(new
                {
                    Error = "The workout session must be in progress.",
                    Code = "WORKOUT_SESSION_NOT_IN_PROGRESS"
                });
            }

            return WorkoutSessionChangeResult.Conflict(new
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

        await store.SaveChangeAsync(session, requestedRowVersion, utcNow, cancellationToken);

        return WorkoutSessionChangeResult.Ok(WorkoutSessionResponseMapper.MapSessionDetailResponse(session));
    }
    private static WorkoutSession CreateSessionSnapshot(Guid sessionId, Guid profileId,
        MemberWorkoutPlanAssignment assignment, WorkoutPlanDay workoutDay, DateOnly workoutDate,
        string timeZoneId, DateTime utcNow, bool allowIndependentExercises, string? notes)
    {
        var session = new WorkoutSession
        {
            Id = sessionId,
            UserProfileId = profileId,

            MemberWorkoutPlanAssignmentId = assignment.Id,

            WorkoutPlanId = assignment.WorkoutPlanId,

            WorkoutPlanDayId = workoutDay.Id,
            AllowFreestyle = workoutDay.AllowFreestyle || allowIndependentExercises,

            WorkoutPlanName = assignment.WorkoutPlan.Name,

            WorkoutPlanVersionNumber =
                assignment.WorkoutPlan.VersionNumber,

            WorkoutDayName = workoutDay.Name,

            WorkoutDayNumber = workoutDay.DayNumber,

            WorkoutDate = workoutDate,

            TimeZoneId = timeZoneId,

            Status = WorkoutSessionStatuses.InProgress,

            StartedAtUtc = utcNow,

            CompletedAtUtc = null,

            CancelledAtUtc = null,

            PausedAtUtc = null,

            TotalPausedSeconds = 0,

            TotalDurationSeconds = null,

            Notes = WorkoutSessionRequestValidator.NormalizeNotes(notes),

            CreatedAtUtc = utcNow,

            UpdatedAtUtc = utcNow
        };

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

        return session;
    }
}
