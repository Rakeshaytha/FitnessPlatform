using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Api.Filters;
namespace FitnessPlatform.Api.Endpoints;

public static class MemberWorkoutPlanAssignmentEndpoints
{
    // ============================================================
    // Step 10.30.6.1
    // Retrieve the authenticated member's active workout assignment.
    // ============================================================

    private static async Task<IResult> GetMemberActiveAssignmentAsync(
        FitnessPlatformDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Retrieve the authenticated user ID from JWT.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // 2. Retrieve the authenticated member's profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile == null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // 3. Retrieve the member's active assignment.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .Include(x => x.WorkoutPlan)
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profile.Id
                    && x.Status == "Active",
                cancellationToken);

        // 4. Verify that an active assignment exists.
        if (assignment == null)
        {
            return Results.NotFound(new
            {
                Error = "You do not have an active workout plan assignment."
            });
        }

        // 5. Return member-facing assignment information.
        // 5. Return strongly typed member-facing assignment information.
        return Results.Ok(MemberTrainingPlanMapper.MapMemberAssignmentResponse(assignment));
    }

    // ============================================================
    // Step 10.30.6.3.4
    // Retrieve the authenticated member's complete assigned workout plan.
    // ============================================================

    private static async Task<IResult> GetMemberActiveWorkoutPlanDetailsAsync(
        FitnessPlatformDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Retrieve authenticated user ID from JWT.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // 2. Retrieve the authenticated member's profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile == null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // 3. Retrieve the active assignment and exact workout plan version.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .Include(x => x.WorkoutPlan)
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profile.Id
                    && x.Status == "Active",
                cancellationToken);

        if (assignment == null)
        {
            return Results.NotFound(new
            {
                Error = "You do not have an active workout plan assignment."
            });
        }

        // 4. Retrieve workout days belonging to the assigned version.
        // Include configured exercises and their Exercise master records.
        var workoutDays = await db.Set<WorkoutPlanDay>()
            .AsNoTracking()
            .Where(x => x.WorkoutPlanId == assignment.WorkoutPlanId)
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Exercise)
            .OrderBy(x => x.DayNumber)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

        // 5. Map the complete workout plan response.
        var response = MemberTrainingPlanMapper.MapMemberWorkoutPlanDetailResponse(
            assignment,
            workoutDays);

        // 6. Return the complete assigned workout plan.
        return Results.Ok(response);
    }

    // ============================================================
    // Step 10.30.6.4.1
    // Retrieve all workout days from the member's assigned plan.
    // ============================================================

    private static async Task<IResult> GetMemberActiveWorkoutDaysAsync(
        FitnessPlatformDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Retrieve authenticated user ID.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // 2. Retrieve authenticated member's profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile == null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // 3. Retrieve the member's active assignment.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profile.Id
                    && x.Status == "Active",
                cancellationToken);

        if (assignment == null)
        {
            return Results.NotFound(new
            {
                Error = "You do not have an active workout plan assignment."
            });
        }

        // 4. Retrieve workout days from the exact assigned version.
        var workoutDays = await db.Set<WorkoutPlanDay>()
            .AsNoTracking()
            .Where(x => x.WorkoutPlanId == assignment.WorkoutPlanId)
            .OrderBy(x => x.DayNumber)
            .ThenBy(x => x.Id)
            .Select(x => new WorkoutPlanDayResponse
            {
                Id = x.Id,
                WorkoutPlanId = x.WorkoutPlanId,
                DayNumber = x.DayNumber,
                Name = x.Name,
                Description = x.Description,
                IsRestDay = x.IsRestDay,
                EstimatedDurationMinutes = x.EstimatedDurationMinutes
            })
            .ToListAsync(cancellationToken);

        // 5. Return the ordered workout schedule.
        return Results.Ok(workoutDays);
    }


    // ============================================================
    // Step 10.30.5.6
    // Retrieve the complete workout plan assignment history.
    // ============================================================

    private static async Task<IResult> GetAdminAssignmentHistoryAsync(Guid profileId, AdminTrainingService training,
        CancellationToken cancellationToken) =>
        (await training.GetAssignmentHistoryAsync(profileId, cancellationToken)).ToHttpResult();

    // ============================================================
    // Step 10.30.6.4.2
    // Retrieve a specific workout day and its configured exercises.
    // ============================================================

    private static async Task<IResult> GetMemberActiveWorkoutDayAsync(
        int dayNumber,
        FitnessPlatformDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Retrieve authenticated user ID.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // 2. Validate the requested day number.
        if (dayNumber <= 0)
        {
            return Results.BadRequest(new
            {
                Error = "Workout day number must be greater than zero."
            });
        }

        // 3. Retrieve the authenticated member's profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile == null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // 4. Retrieve the member's active assignment.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profile.Id
                    && x.Status == "Active",
                cancellationToken);

        if (assignment == null)
        {
            return Results.NotFound(new
            {
                Error = "You do not have an active workout plan assignment."
            });
        }

        // 5. Retrieve the requested day from the exact assigned version.
        var workoutDay = await db.Set<WorkoutPlanDay>()
            .AsNoTracking()
            .Include(x => x.Exercises)
                .ThenInclude(x => x.Exercise)
            .SingleOrDefaultAsync(
                x => x.WorkoutPlanId == assignment.WorkoutPlanId
                    && x.DayNumber == dayNumber,
                cancellationToken);

        if (workoutDay == null)
        {
            return Results.NotFound(new
            {
                Error = "The requested workout day was not found in your assigned workout plan."
            });
        }

        // 6. Map workout day and ordered exercise details.
        var response = MemberTrainingPlanMapper.MapWorkoutDayDetailResponse(workoutDay);

        // 7. Return the requested workout day.
        return Results.Ok(response);
    }


    // ============================================================
    // Step 10.30.6.5.1
    // Retrieve all exercises for a specific assigned workout day.
    // ============================================================

    private static async Task<IResult> GetMemberActiveWorkoutDayExercisesAsync(
        int dayNumber,
        FitnessPlatformDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Retrieve authenticated user ID.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // 2. Validate workout day number.
        if (dayNumber <= 0)
        {
            return Results.BadRequest(new
            {
                Error = "Workout day number must be greater than zero."
            });
        }

        // 3. Retrieve authenticated member's profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile == null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // 4. Retrieve the member's active assignment.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profile.Id
                    && x.Status == "Active",
                cancellationToken);

        if (assignment == null)
        {
            return Results.NotFound(new
            {
                Error = "You do not have an active workout plan assignment."
            });
        }

        // 5. Retrieve the requested workout day
        // from the exact assigned workout plan version.
        var workoutDay = await db.Set<WorkoutPlanDay>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.WorkoutPlanId == assignment.WorkoutPlanId
                    && x.DayNumber == dayNumber,
                cancellationToken);

        if (workoutDay == null)
        {
            return Results.NotFound(new
            {
                Error = "The requested workout day was not found in your assigned workout plan."
            });
        }

        // 6. Retrieve configured exercises and Exercise master details.
        var exercises = await db.Set<WorkoutPlanExercise>()
            .AsNoTracking()
            .Include(x => x.Exercise)
            .Where(x => x.WorkoutPlanDayId == workoutDay.Id)
            .OrderBy(x => x.ExerciseOrder)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

        // 7. Map exercise details.
        var response = exercises
            .Select(MemberTrainingPlanMapper.MapWorkoutExerciseDetailResponse)
            .ToList();

        // 8. Return ordered exercises.
        return Results.Ok(response);
    }

    // ============================================================
    // Step 10.30.6.5.2
    // Retrieve an individual configured exercise from an assigned day.
    // ============================================================

    private static async Task<IResult> GetMemberActiveWorkoutExerciseAsync(
        int dayNumber,
        Guid workoutPlanExerciseId,
        FitnessPlatformDbContext db,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Retrieve authenticated user ID.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // 2. Validate workout day number.
        if (dayNumber <= 0)
        {
            return Results.BadRequest(new
            {
                Error = "Workout day number must be greater than zero."
            });
        }

        // 3. Validate configured exercise ID.
        if (workoutPlanExerciseId == Guid.Empty)
        {
            return Results.BadRequest(new
            {
                Error = "A valid workout plan exercise ID is required."
            });
        }

        // 4. Retrieve the authenticated member's profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile == null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // 5. Retrieve the member's active assignment.
        var assignment = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.UserProfileId == profile.Id
                    && x.Status == "Active",
                cancellationToken);

        if (assignment == null)
        {
            return Results.NotFound(new
            {
                Error = "You do not have an active workout plan assignment."
            });
        }

        // 6. Retrieve the requested workout day
        // from the exact assigned workout plan version.
        var workoutDay = await db.Set<WorkoutPlanDay>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.WorkoutPlanId == assignment.WorkoutPlanId
                    && x.DayNumber == dayNumber,
                cancellationToken);

        if (workoutDay == null)
        {
            return Results.NotFound(new
            {
                Error = "The requested workout day was not found in your assigned workout plan."
            });
        }

        // 7. Retrieve the requested configured exercise.
        // Ensure it belongs to the member's assigned workout day.
        var exercise = await db.Set<WorkoutPlanExercise>()
            .AsNoTracking()
            .Include(x => x.Exercise)
            .SingleOrDefaultAsync(
                x => x.Id == workoutPlanExerciseId
                    && x.WorkoutPlanDayId == workoutDay.Id,
                cancellationToken);

        if (exercise == null)
        {
            return Results.NotFound(new
            {
                Error = "The requested exercise was not found in your assigned workout day."
            });
        }

        // 8. Map exercise details.
        var response = MemberTrainingPlanMapper.MapWorkoutExerciseDetailResponse(exercise);

        // 9. Return the requested configured exercise.
        return Results.Ok(response);
    }

    // ============================================================
    // Step 10.30.5.5
    // Retrieve the active workout plan assignment for a member.
    // ============================================================

    private static async Task<IResult> GetAdminActiveAssignmentAsync(Guid profileId, AdminTrainingService training,
        CancellationToken cancellationToken) =>
        (await training.GetActiveAssignmentAsync(profileId, cancellationToken)).ToHttpResult();
    public static void MapMemberWorkoutPlanAssignmentEndpoints(
        this WebApplication app)
    {
        // ============================================================
        // Administrator Workout Plan Assignment Endpoints
        // ============================================================

        app.MapGet("/api/admin/members", async (
            string? search,
            int? page,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            const int pageSize = 25;
            var currentPage = page ?? 1;
            if (currentPage < 1 || ((long)currentPage - 1) * pageSize > int.MaxValue)
            {
                return Results.BadRequest(new { Error = "Invalid page number." });
            }

            var query =
                from profile in db.UserProfiles.AsNoTracking()
                join user in db.Users on profile.UserId equals user.Id
                where user.IsActive && db.UserRoles.Any(link =>
                    link.UserId == user.Id && db.Roles.Any(role => role.Id == link.RoleId && role.NormalizedName == "MEMBER"))
                select new { profile.Id, profile.FirstName, profile.LastName, user.Email };

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x => x.FirstName.Contains(term) || x.LastName.Contains(term) ||
                    (x.Email != null && x.Email.Contains(term)));
            }

            var rows = await query.OrderBy(x => x.FirstName).ThenBy(x => x.LastName).ThenBy(x => x.Id)
                .Skip((currentPage - 1) * pageSize).Take(pageSize + 1)
                .Select(x => new AdminMemberListItem(x.Id, x.FirstName, x.LastName, x.Email ?? ""))
                .ToListAsync(cancellationToken);

            return Results.Ok(new AdminCatalogPage<AdminMemberListItem>(
                currentPage, rows.Count > pageSize, rows.Take(pageSize).ToList()));
        })
        .RequireAuthorization(policy => policy.RequireRole("Admin"))
        .WithName("ListAdminMembers");

        var adminGroup = app.MapGroup(
            "/api/admin/members/{profileId:guid}/workout-plans");

        adminGroup.RequireAuthorization(
            policy => policy.RequireRole("Admin"));

        // Assign or reassign workout plan.
        adminGroup.MapPost("/assign", AssignWorkoutPlanAsync)
            .WithName("AssignMemberWorkoutPlan")
            .WithTags("Admin Member Workout Plans");

        // Retrieve active assignment.
        adminGroup.MapGet("/active", GetAdminActiveAssignmentAsync)
            .WithName("GetAdminActiveWorkoutPlanAssignment")
            .WithTags("Admin Member Workout Plans");

        // Retrieve assignment history.
        adminGroup.MapGet("/history", GetAdminAssignmentHistoryAsync)
            .WithName("GetAdminWorkoutPlanAssignmentHistory")
            .WithTags("Admin Member Workout Plans");


        // ============================================================
        // Member Workout Plan Assignment Endpoints
        // ============================================================

        var memberGroup = app.MapGroup(
            "/api/member/workout-plans");

        memberGroup.RequireAuthorization(
            policy => policy.RequireRole("Member"));

        memberGroup.MapMemberPlanBuilder();

        // Retrieve active assignment summary.
        memberGroup.MapGet("/active", GetMemberActiveAssignmentAsync)
            .WithName("GetMemberActiveWorkoutPlanAssignment")
            .WithTags("Member Workout Plans")
            .Produces<MemberActiveWorkoutPlanResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // ============================================================
        // Step 10.30.6.4.2
        // Retrieve an individual workout day with exercises.
        // ============================================================

        memberGroup.MapGet(
                "/active/days/{dayNumber:int}",
                GetMemberActiveWorkoutDayAsync)
            .WithName("GetMemberActiveWorkoutDay")
            .WithTags("Member Workout Plans")
            .WithSummary("Retrieve a specific assigned workout day.")
            .WithDescription(
                "Returns the requested workout day and its ordered exercises " +
                "from the authenticated member's exact assigned workout plan version.")
            .Produces<WorkoutPlanDayDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // ============================================================
        // Step 10.30.6.5.1
        // Retrieve all exercises for an assigned workout day.
        // ============================================================

        memberGroup.MapGet(
                "/active/days/{dayNumber:int}/exercises",
                GetMemberActiveWorkoutDayExercisesAsync)
            .WithName("GetMemberActiveWorkoutDayExercises")
            .WithTags("Member Workout Plans")
            .WithSummary("Retrieve exercises for a specific assigned workout day.")
            .WithDescription(
                "Returns the ordered exercises, sets, repetitions, " +
                "rest periods, durations and training notes from " +
                "the member's exact assigned workout plan version.")
            .Produces<List<WorkoutPlanExerciseDetailResponse>>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // ============================================================
        // Step 10.30.6.5.2
        // Retrieve an individual configured workout exercise.
        // ============================================================

        memberGroup.MapGet(
                "/active/days/{dayNumber:int}/exercises/{workoutPlanExerciseId:guid}",
                GetMemberActiveWorkoutExerciseAsync)
            .WithName("GetMemberActiveWorkoutExercise")
            .WithTags("Member Workout Plans")
            .WithSummary("Retrieve an individual assigned workout exercise.")
            .WithDescription(
                "Returns a specific exercise configuration, including " +
                "sets, repetitions, rest periods, duration and training notes " +
                "from the member's exact assigned workout plan version.")
            .Produces<WorkoutPlanExerciseDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // ============================================================
        // Step 10.30.6.3.5
        // Retrieve complete assigned workout plan details.
        // ============================================================

        memberGroup.MapGet(
                "/active/details",
                GetMemberActiveWorkoutPlanDetailsAsync)
            .WithName("GetMemberActiveWorkoutPlanDetails")
            .WithTags("Member Workout Plans")
            .WithSummary(
                "Retrieve the member's complete assigned workout plan.")
            .WithDescription(
                "Returns the authenticated member's active workout plan " +
                "assignment, exact assigned version, workout days, " +
                "rest days and ordered exercises.")
            .Produces<MemberWorkoutPlanDetailResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // ============================================================
        // Step 10.30.6.4.1
        // Retrieve the member's assigned workout schedule.
        // ============================================================

        memberGroup.MapGet(
                "/active/days",
                GetMemberActiveWorkoutDaysAsync)
            .WithName("GetMemberActiveWorkoutDays")
            .WithTags("Member Workout Plans")
            .WithSummary("Retrieve the member's assigned workout schedule.")
            .WithDescription(
                "Returns the ordered workout days and rest days " +
                "from the member's exact assigned workout plan version.")
            .Produces<List<WorkoutPlanDayResponse>>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        // ============================================================
        // Step 10.30.8.3
        // Retrieve the member's workout plan assignment history.
        // ============================================================

        memberGroup.MapGet(
                "/history",
                GetMemberAssignmentHistoryAsync)
            .WithName("GetMemberWorkoutPlanAssignmentHistory")
            .WithTags("Member Workout Plans")
            .WithSummary(
                "Retrieve the member's workout plan assignment history.")
            .WithDescription(
                "Returns all current and previous workout plan " +
                "assignments belonging to the authenticated member, " +
                "including their exact assigned workout plan versions.")
            .Produces<MemberWorkoutPlanHistoryResponse>(
                StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }


    private static async Task<IResult> AssignWorkoutPlanAsync(Guid profileId, AssignWorkoutPlanRequest request,
        AdminTrainingService training, HttpContext httpContext, CancellationToken cancellationToken)
    {
        try
        {
            return (await training.AssignAsync(GetAuthenticatedUserId(httpContext), profileId, request, cancellationToken))
                .ToHttpResult();
        }
        catch (Exception exception) when (SqlConcurrencyExceptionHelper.IsConcurrencyConflict(exception))
        {
            return Results.Conflict(new
            {
                Error = "The workout plan assignment conflicts with another database operation. Refresh the data and try again.",
                Code = "CONCURRENCY_CONFLICT"
            });
        }
    }

    // ============================================================
    // Step 10.30.6.3.3.3
    // Map complete member workout plan details.
    // ============================================================

    private static async Task<IResult> GetMemberAssignmentHistoryAsync(
    FitnessPlatformDbContext db,
    HttpContext httpContext,
    CancellationToken cancellationToken)
    {
        // Step 1: Retrieve authenticated member ID.
        var userId = GetAuthenticatedUserId(httpContext);

        if (!userId.HasValue)
        {
            return Results.Unauthorized();
        }

        // Step 2: Retrieve member profile.
        var profile = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.UserId == userId.Value,
                cancellationToken);

        if (profile is null)
        {
            return Results.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        // Step 3: Retrieve all current and historical assignments.
        var assignments = await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .Include(x => x.WorkoutPlan)
            .Where(x => x.UserProfileId == profile.Id)
            .OrderByDescending(x => x.AssignedAtUtc)
            .ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

        // Step 4: Map member-facing responses.
        var assignmentResponses = assignments
            .Select(MemberTrainingPlanMapper.MapMemberAssignmentResponse)
            .ToList();

        // Step 5: Identify active assignment.
        var activeAssignment = assignmentResponses
            .SingleOrDefault(x => x.Status == "Active");

        // Step 6: Prepare response.
        var response = new MemberWorkoutPlanHistoryResponse
        {
            UserProfileId = profile.Id,
            TotalAssignments = assignmentResponses.Count,
            ActiveAssignment = activeAssignment,
            Assignments = assignmentResponses
        };

        return Results.Ok(response);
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

}