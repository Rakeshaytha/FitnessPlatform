using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Api.Filters;
using Microsoft.EntityFrameworkCore;

using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.Application.WorkoutPlans;
namespace FitnessPlatform.Api.Endpoints;

public static class WorkoutPlanEndpoints
{
    internal static bool ValidInitialDay(CreateWorkoutPlanDayRequest day) =>
        day.DayNumber is >= 1 and <= 7 &&
        !string.IsNullOrWhiteSpace(day.Name) && day.Name.Trim().Length <= 150 &&
        (day.Description?.Length ?? 0) <= 1000 &&
        day.EstimatedDurationMinutes is null or (>= 0 and <= 300) &&
        (day.IsRestDay
            ? day.Exercises is null or { Count: 0 }
            : day.Exercises is { Count: > 0 } exercises &&
              exercises.All(x => x is not null && ValidInitialExercise(x)) &&
              exercises.Select(x => x.ExerciseId).Distinct().Count() == exercises.Count &&
              exercises.Select(x => x.ExerciseOrder).Distinct().Count() == exercises.Count);

    internal static void AddInitialExercises(FitnessPlatformDbContext db, Guid dayId,
        List<AddWorkoutPlanExerciseRequest>? exercises)
    {
        if (exercises is not { Count: > 0 }) return;

        db.WorkoutPlanExercises.AddRange(exercises.Select(x => new WorkoutPlanExercise
        {
            Id = Guid.NewGuid(),
            WorkoutPlanDayId = dayId,
            ExerciseId = x.ExerciseId,
            ExerciseOrder = x.ExerciseOrder,
            Sets = x.Sets,
            Reps = x.Reps,
            RestSeconds = x.RestSeconds,
            DurationSeconds = x.DurationSeconds,
            Notes = x.Notes?.Trim() ?? ""
        }));
    }

    private static bool ValidInitialExercise(AddWorkoutPlanExerciseRequest request) =>
        request.ExerciseId != Guid.Empty &&
        request.ExerciseOrder >= 1 &&
        request.Sets is >= 1 and <= 20 &&
        request.Reps is >= 0 and <= 500 &&
        request.RestSeconds is >= 0 and <= 3600 &&
        request.DurationSeconds is null or (>= 1 and <= 14400) &&
        (request.Reps > 0 || request.DurationSeconds.HasValue) &&
        (request.Notes?.Length ?? 0) <= 1000;

    internal static bool ValidNutrition(string? goal, string? diet, string? cuisine) =>
        (goal?.Length ?? 0) <= 80 && (diet?.Length ?? 0) <= 50 && (cuisine?.Length ?? 0) <= 50;

    internal static string? OptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static IEndpointRouteBuilder MapWorkoutPlanEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/workout-plans")
            .WithTags("Workout Plans")
            .RequireAuthorization(policy =>
                policy.RequireRole("Admin"));
        group.AddEndpointFilter(async (context, next) =>
        {
            if (Guid.TryParse(context.HttpContext.Request.RouteValues["planId"]?.ToString(), out var planId))
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<FitnessPlatformDbContext>();
                if (await db.WorkoutPlans.AnyAsync(plan => plan.Id == planId && plan.OwnerProfileId != null,
                    context.HttpContext.RequestAborted))
                {
                    return Results.NotFound(new { Error = "Workout plan not found." });
                }
            }

            return await next(context);
        });

        // CREATE WORKOUT PLAN
        group.MapGet("/", async (
            string? search,
            bool? assignableOnly,
            bool? pendingApprovalOnly,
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

            var query = db.WorkoutPlans.AsNoTracking().Where(plan => plan.OwnerProfileId == null);
            if (pendingApprovalOnly == true)
            {
                query = query.Where(x => x.IsLatestVersion && x.IsActive && x.ReviewStatus == "In Review");
            }

            if (assignableOnly == true)
            {
                query = query.Where(x => x.IsLatestVersion && x.IsActive && x.ReviewStatus == "Approved");
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x => x.Name.Contains(term) || x.GoalCode.Contains(term));
            }

            var rows = await query.OrderBy(x => x.Name).ThenByDescending(x => x.VersionNumber).ThenBy(x => x.Id)
                .Skip((currentPage - 1) * pageSize).Take(pageSize + 1)
                .Select(x => new AdminWorkoutPlanListItem(
                    x.Id, x.Name, x.GoalCode, x.ReviewStatus, x.IsActive, x.IsLatestVersion, x.VersionNumber))
                .ToListAsync(cancellationToken);

            return Results.Ok(new AdminCatalogPage<AdminWorkoutPlanListItem>(
                currentPage, rows.Count > pageSize, rows.Take(pageSize).ToList()));
        })
        .WithName("ListAdminWorkoutPlans");

        group.MapPost("/", async (
            CreateWorkoutPlanRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (request is null ||
                string.IsNullOrWhiteSpace(request.Name) ||
                string.IsNullOrWhiteSpace(request.GoalCode) ||
                string.IsNullOrWhiteSpace(request.ExperienceLevel) ||
                string.IsNullOrWhiteSpace(request.TrainingLocation))
            {
                return Results.BadRequest(new
                {
                    Error = "Name, GoalCode, ExperienceLevel and TrainingLocation are required."
                });
            }

            if (request.Name.Trim().Length > 200 ||
                (request.Description?.Length ?? 0) > 2000 ||
                request.GoalCode.Trim().Length > 50 ||
                !ValidNutrition(request.NutritionGoal, request.DietType, request.Cuisine) ||
                request.ExperienceLevel.Trim().Length > 50 ||
                request.TrainingLocation.Trim().Length > 50)
            {
                return Results.BadRequest(new
                {
                    Error = "One or more fields exceed the allowed length."
                });
            }

            if (request.DaysPerWeek < 1 ||
                request.DaysPerWeek > 7)
            {
                return Results.BadRequest(new
                {
                    Error = "DaysPerWeek must be between 1 and 7."
                });
            }

            if (request.DurationWeeks < 1 ||
                request.DurationWeeks > 52)
            {
                return Results.BadRequest(new
                {
                    Error = "DurationWeeks must be between 1 and 52."
                });
            }

            if (request.Days is { } days)
            {
                if (days.Count is < 1 or > 7 || days.Any(x => x is null || !ValidInitialDay(x)) ||
                    !days.Any(x => !x.IsRestDay) ||
                    days.Select(x => x.DayNumber).Distinct().Count() != days.Count)
                {
                    return Results.BadRequest(new
                    {
                        Error = "Provide valid, uniquely numbered workout days, including at least one training day with exercises."
                    });
                }

                var exerciseIds = days.SelectMany(x => x.Exercises ?? []).Select(x => x.ExerciseId).Distinct().ToList();
                var eligible = await db.Exercises.CountAsync(x =>
                    exerciseIds.Contains(x.Id) && x.IsActive && x.ReviewStatus == "Approved", cancellationToken);
                if (eligible != exerciseIds.Count)
                {
                    return Results.BadRequest(new { Error = "Choose only active and approved exercises." });
                }
            }

            var now = DateTime.UtcNow;
            var newPlanId = Guid.NewGuid();

            var plan = new WorkoutPlan
            {
                Id = newPlanId,

                VersionNumber = 1,
                VersionGroupId = newPlanId,
                PreviousVersionId = null,
                IsLatestVersion = true,
                 Name = request.Name.Trim(),
                Description = request.Description?.Trim() ?? string.Empty,
                GoalCode = request.GoalCode.Trim(),
                NutritionGoal = OptionalText(request.NutritionGoal),
                DietType = OptionalText(request.DietType),
                Cuisine = OptionalText(request.Cuisine),
                ExperienceLevel = request.ExperienceLevel.Trim(),
                TrainingLocation = request.TrainingLocation.Trim(),
                DaysPerWeek = request.DaysPerWeek,
                DurationWeeks = request.DurationWeeks,
                IsActive = true,
                ReviewStatus = "Draft",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            db.WorkoutPlans.Add(plan);
            if (request.Days is { } initialDays)
            {
                foreach (var initial in initialDays)
                {
                    var day = new WorkoutPlanDay
                    {
                        Id = Guid.NewGuid(),
                        WorkoutPlanId = plan.Id,
                        DayNumber = initial.DayNumber,
                        Name = initial.Name.Trim(),
                        Description = initial.Description?.Trim() ?? "",
                        IsRestDay = initial.IsRestDay,
                        EstimatedDurationMinutes = initial.EstimatedDurationMinutes
                    };
                    db.WorkoutPlanDays.Add(day);
                    AddInitialExercises(db, day.Id, initial.Exercises);
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/admin/workout-plans/{plan.Id}",
                new WorkoutPlanResponse
                {
                    Id = plan.Id,
                    Name = plan.Name,
                    Description = plan.Description,
                    GoalCode = plan.GoalCode,
                    NutritionGoal = plan.NutritionGoal,
                    DietType = plan.DietType,
                    Cuisine = plan.Cuisine,
                    ExperienceLevel = plan.ExperienceLevel,
                    TrainingLocation = plan.TrainingLocation,
                    DaysPerWeek = plan.DaysPerWeek,
                    DurationWeeks = plan.DurationWeeks,
                    IsActive = plan.IsActive,
                    ReviewStatus = plan.ReviewStatus,
                    RejectionReason = plan.RejectionReason,
                ReviewComment = plan.ReviewComment,
                    CreatedAtUtc = plan.CreatedAtUtc,
                    UpdatedAtUtc = plan.UpdatedAtUtc
                });
        })
        .WithName("CreateWorkoutPlan");

        // UPDATE WORKOUT PLAN
        group.MapPut("/{planId:guid}", async (
            Guid planId,
            UpdateWorkoutPlanRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            // Prevent modifications to historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }

            if (request is null ||
                string.IsNullOrWhiteSpace(request.Name) ||
                string.IsNullOrWhiteSpace(request.GoalCode) ||
                string.IsNullOrWhiteSpace(request.ExperienceLevel) ||
                string.IsNullOrWhiteSpace(request.TrainingLocation))
            {
                return Results.BadRequest(new
                {
                    Error = "Name, GoalCode, ExperienceLevel and TrainingLocation are required."
                });
            }

            if (request.Name.Trim().Length > 200 ||
                (request.Description?.Length ?? 0) > 2000 ||
                request.GoalCode.Trim().Length > 50 ||
                !ValidNutrition(request.NutritionGoal, request.DietType, request.Cuisine) ||
                request.ExperienceLevel.Trim().Length > 50 ||
                request.TrainingLocation.Trim().Length > 50)
            {
                return Results.BadRequest(new
                {
                    Error = "One or more fields exceed the allowed length."
                });
            }

            if (request.DaysPerWeek < 1 ||
                request.DaysPerWeek > 7)
            {
                return Results.BadRequest(new
                {
                    Error = "DaysPerWeek must be between 1 and 7."
                });
            }

            if (request.DurationWeeks < 1 ||
                request.DurationWeeks > 52)
            {
                return Results.BadRequest(new
                {
                    Error = "DurationWeeks must be between 1 and 52."
                });
            }

            plan.Name = request.Name.Trim();
            plan.Description = request.Description?.Trim() ?? string.Empty;
            plan.GoalCode = request.GoalCode.Trim();
            if (request.NutritionGoal is not null) plan.NutritionGoal = OptionalText(request.NutritionGoal);
            if (request.DietType is not null) plan.DietType = OptionalText(request.DietType);
            if (request.Cuisine is not null) plan.Cuisine = OptionalText(request.Cuisine);
            plan.ExperienceLevel = request.ExperienceLevel.Trim();
            plan.TrainingLocation = request.TrainingLocation.Trim();
            plan.DaysPerWeek = request.DaysPerWeek;
            plan.DurationWeeks = request.DurationWeeks;
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new WorkoutPlanResponse
            {
                Id = plan.Id,
                Name = plan.Name,
                Description = plan.Description,
                GoalCode = plan.GoalCode,
                NutritionGoal = plan.NutritionGoal,
                DietType = plan.DietType,
                Cuisine = plan.Cuisine,
                ExperienceLevel = plan.ExperienceLevel,
                TrainingLocation = plan.TrainingLocation,
                DaysPerWeek = plan.DaysPerWeek,
                DurationWeeks = plan.DurationWeeks,
                IsActive = plan.IsActive,
                ReviewStatus = plan.ReviewStatus,
                RejectionReason = plan.RejectionReason,
                ReviewComment = plan.ReviewComment,
                CreatedAtUtc = plan.CreatedAtUtc,
                UpdatedAtUtc = plan.UpdatedAtUtc
            });
        })
        .WithName("UpdateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();
        // DEACTIVATE WORKOUT PLAN
        group.MapPatch("/{planId:guid}/deactivate", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            // Verify workout plan exists
            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            // Prevent deactivating historical workout plan versions
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            // Prevent deactivating an already inactive workout plan
            if (!plan.IsActive)
            {
                return Results.Conflict(new
                {
                    Error = "Workout plan is already inactive."
                });
            }

            plan.IsActive = false;
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                plan.Id,
                plan.IsActive,
                plan.UpdatedAtUtc
            });
        })
        .WithName("DeactivateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // ADD WORKOUT DAY
        group.MapPost("/{planId:guid}/days", async (
            Guid planId,
            CreateWorkoutPlanDayRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent adding workout days to historical plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            // An inactive empty draft must be able to add its first day before it can be activated.
            var canAddDay = WorkoutPlanReviewWorkflowValidator.CanEdit(plan.ReviewStatus, plan.IsActive);
            if (!canAddDay && !plan.IsActive && WorkoutPlanReviewWorkflowValidator.CanEdit(plan.ReviewStatus, true))
            {
                canAddDay = !await db.WorkoutPlanDays.AnyAsync(day => day.WorkoutPlanId == planId, cancellationToken);
            }

            if (!canAddDay)
            {
                return Results.Conflict(new { Error = "Only active Draft or Rejected workout plans can be edited." });
            }

            if (request.DayNumber < 1 ||
                request.DayNumber > 7)
            {
                return Results.BadRequest(new
                {
                    Error = "DayNumber must be between 1 and 7."
                });
            }

            if (string.IsNullOrWhiteSpace(request.Name) ||
                request.Name.Trim().Length > 150 ||
                (request.Description?.Length ?? 0) > 1000)
            {
                return Results.BadRequest(new
                {
                    Error = "Invalid workout day name or description."
                });
            }

            if (request.EstimatedDurationMinutes.HasValue &&
                (request.EstimatedDurationMinutes.Value < 0 ||
                 request.EstimatedDurationMinutes.Value > 300))
            {
                return Results.BadRequest(new
                {
                    Error = "Estimated duration must be between 0 and 300 minutes."
                });
            }


            var exists = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                db.WorkoutPlanDays,
                d => d.WorkoutPlanId == planId &&
                     d.DayNumber == request.DayNumber,
                cancellationToken);


            if (exists)
            {
                return Results.Conflict(new
                {
                    Error = "This day already exists in the workout plan."
                });
            }

            if (request.Exercises is { } exercises)
            {
                if (request.IsRestDay ? exercises.Count != 0 : exercises.Count == 0)
                {
                    return Results.BadRequest(new
                    {
                        Error = request.IsRestDay ? "Rest days cannot contain exercises." : "Add at least one exercise to the training day."
                    });
                }

                if (exercises.Any(x => x is null || !ValidInitialExercise(x)) ||
                    exercises.Select(x => x.ExerciseId).Distinct().Count() != exercises.Count ||
                    exercises.Select(x => x.ExerciseOrder).Distinct().Count() != exercises.Count)
                {
                    return Results.BadRequest(new { Error = "Enter valid values and choose a different exercise for each row." });
                }

                if (exercises.Count > 0)
                {
                    var ids = exercises.Select(x => x.ExerciseId).ToList();
                    var approved = await db.Exercises.CountAsync(x =>
                        ids.Contains(x.Id) && x.IsActive && x.ReviewStatus == "Approved", cancellationToken);
                    if (approved != ids.Count)
                    {
                        return Results.BadRequest(new { Error = "Choose only active and approved exercises." });
                    }
                }
            }

            var day = new WorkoutPlanDay
            {
                Id = Guid.NewGuid(),
                WorkoutPlanId = planId,
                DayNumber = request.DayNumber,
                Name = request.Name.Trim(),
                Description = request.Description?.Trim() ?? string.Empty,
                IsRestDay = request.IsRestDay,
                EstimatedDurationMinutes =
                    request.EstimatedDurationMinutes
            };

            db.WorkoutPlanDays.Add(day);
            AddInitialExercises(db, day.Id, request.Exercises);
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/admin/workout-plans/{planId}/days/{day.Id}",
                new WorkoutPlanDayResponse
                {
                    Id = day.Id,
                    WorkoutPlanId = day.WorkoutPlanId,
                    DayNumber = day.DayNumber,
                    Name = day.Name,
                    Description = day.Description,
                    IsRestDay = day.IsRestDay,
                    EstimatedDurationMinutes =
                        day.EstimatedDurationMinutes
                });
        })
        .WithName("AddWorkoutPlanDay").AddEndpointFilter<SerializableTransactionFilter>();

        // UPDATE WORKOUT DAY
        group.MapPut("/{planId:guid}/days/{dayId:guid}", async (
            Guid planId,
            Guid dayId,
            UpdateWorkoutPlanDayRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Verify workout plan exists
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent updates to workout days in historical plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            // Step 2: Verify workout plan can be edited
            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }

            // Step 3: Verify workout day exists and belongs to plan
            var day = await db.WorkoutPlanDays
                .FindAsync(new object[] { dayId }, cancellationToken);

            if (day is null || day.WorkoutPlanId != planId)
            {
                return Results.NotFound(new
                {
                    Error = "Workout day not found."
                });
            }

            // Step 4: Validate day number
            if (request.DayNumber < 1 || request.DayNumber > 7)
            {
                return Results.BadRequest(new
                {
                    Error = "DayNumber must be between 1 and 7."
                });
            }

            // Step 5: Validate name and description
            if (string.IsNullOrWhiteSpace(request.Name) ||
                request.Name.Trim().Length > 150 ||
                (request.Description?.Length ?? 0) > 1000)
            {
                return Results.BadRequest(new
                {
                    Error = "Invalid workout day name or description."
                });
            }

            // Step 6: Validate estimated duration
            if (request.EstimatedDurationMinutes.HasValue &&
                (request.EstimatedDurationMinutes.Value < 0 ||
                 request.EstimatedDurationMinutes.Value > 300))
            {
                return Results.BadRequest(new
                {
                    Error = "Estimated duration must be between 0 and 300 minutes."
                });
            }

            // Step 7: Prevent duplicate day numbers
            var duplicateExists = await Microsoft.EntityFrameworkCore
                .EntityFrameworkQueryableExtensions.AnyAsync(
                    db.WorkoutPlanDays,
                    d => d.WorkoutPlanId == planId &&
                         d.DayNumber == request.DayNumber &&
                         d.Id != dayId,
                    cancellationToken);

            if (duplicateExists)
            {
                return Results.Conflict(new
                {
                    Error = "This day already exists in the workout plan."
                });
            }

            // Step 8: Update workout day
            day.DayNumber = request.DayNumber;
            day.Name = request.Name.Trim();
            day.Description = request.Description?.Trim() ?? string.Empty;
            day.IsRestDay = request.IsRestDay;
            day.EstimatedDurationMinutes =
                request.EstimatedDurationMinutes;

            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 9: Return updated workout day
            return Results.Ok(new WorkoutPlanDayResponse
            {
                Id = day.Id,
                WorkoutPlanId = day.WorkoutPlanId,
                DayNumber = day.DayNumber,
                Name = day.Name,
                Description = day.Description,
                IsRestDay = day.IsRestDay,
                EstimatedDurationMinutes =
                    day.EstimatedDurationMinutes
            });
        })
        .WithName("UpdateWorkoutPlanDay").AddEndpointFilter<SerializableTransactionFilter>();

        // DELETE WORKOUT DAY
        group.MapDelete("/{planId:guid}/days/{dayId:guid}", async (
            Guid planId,
            Guid dayId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Verify workout plan exists
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
      
      

            // Prevent deletion of workout days from historical plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            // Step 2: Verify workout plan can be edited
            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }

            // Step 3: Verify workout day exists and belongs to plan
            var day = await db.WorkoutPlanDays
                .FindAsync(new object[] { dayId }, cancellationToken);

            if (day is null || day.WorkoutPlanId != planId)
            {
                return Results.NotFound(new
                {
                    Error = "Workout day not found."
                });
            }

            // Step 4: Delete workout day
            // Related exercise assignments are deleted through EF Core cascade behavior.
            db.WorkoutPlanDays.Remove(day);

            // Step 5: Update parent workout plan timestamp
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 6: Return successful deletion
            return Results.NoContent();
        })
        .WithName("DeleteWorkoutPlanDay").AddEndpointFilter<SerializableTransactionFilter>();

        // ADD EXERCISE TO WORKOUT DAY
        group.MapPost("/{planId:guid}/days/{dayId:guid}/exercises", async (
            Guid planId,
            Guid dayId,
            AddWorkoutPlanExerciseRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent adding exercises to historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }


            var day = await db.WorkoutPlanDays
                .FindAsync(new object[] { dayId }, cancellationToken);

            if (day is null || day.WorkoutPlanId != planId)
            {
                return Results.NotFound(new
                {
                    Error = "Workout day not found in this plan."
                });
            }

            if (day.IsRestDay)
            {
                return Results.BadRequest(new
                {
                    Error = "Cannot assign exercises to a rest day."
                });
            }

            if (request.ExerciseId == Guid.Empty ||
                request.ExerciseOrder < 1 ||
                request.Sets < 1 ||
                request.Sets > 20 ||
                request.Reps < 0 ||
                request.Reps > 500 ||
                request.RestSeconds < 0 ||
                request.RestSeconds > 3600 ||
                (request.DurationSeconds.HasValue &&
                 (request.DurationSeconds.Value < 1 ||
                  request.DurationSeconds.Value > 14400)) ||
                (request.Notes?.Length ?? 0) > 1000)
            {
                return Results.BadRequest(new
                {
                    Error = "Invalid exercise assignment values."
                });
            }

            // Verify that the exercise exists in Exercise Master.
            var exercise = await db.Exercises
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    e => e.Id == request.ExerciseId,
                    cancellationToken);

            if (exercise is null)
            {
                return Results.NotFound(new
                {
                    Error = "Exercise not found in Exercise Master."
                });
            }

            // Only active and approved exercises can be added
            // to new workout plan content.
            if (!exercise.IsActive ||
                exercise.ReviewStatus != "Approved")
            {
                return Results.Conflict(new
                {
                    Error = "Only active and approved exercises can be added to workout plans.",
                    Code = "EXERCISE_NOT_AVAILABLE"
                });
            }

            var orderExists =
                await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                    db.WorkoutPlanExercises,
                    e => e.WorkoutPlanDayId == dayId &&
                         e.ExerciseOrder == request.ExerciseOrder,
                    cancellationToken);

            if (orderExists)
            {
                return Results.Conflict(new
                {
                    Error = "Exercise order already exists for this workout day."
                });
            }

            var assignment = new WorkoutPlanExercise
            {
                Id = Guid.NewGuid(),
                WorkoutPlanDayId = dayId,
                ExerciseId = request.ExerciseId,
                ExerciseOrder = request.ExerciseOrder,
                Sets = request.Sets,
                Reps = request.Reps,
                RestSeconds = request.RestSeconds,
                DurationSeconds = request.DurationSeconds,
                Notes = request.Notes?.Trim() ?? string.Empty
            };

            db.WorkoutPlanExercises.Add(assignment);
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/admin/workout-plans/{planId}/days/{dayId}/exercises/{assignment.Id}",
                new WorkoutPlanExerciseResponse
                {
                    Id = assignment.Id,
                    WorkoutPlanDayId = assignment.WorkoutPlanDayId,
                    ExerciseId = assignment.ExerciseId,
                    ExerciseOrder = assignment.ExerciseOrder,
                    Sets = assignment.Sets,
                    Reps = assignment.Reps,
                    RestSeconds = assignment.RestSeconds,
                    DurationSeconds = assignment.DurationSeconds,
                    Notes = assignment.Notes
                });
        })
        .WithName("AddWorkoutPlanExercise").AddEndpointFilter<SerializableTransactionFilter>();

        // UPDATE EXERCISE ASSIGNMENT IN WORKOUT DAY
        group.MapPut("/{planId:guid}/days/{dayId:guid}/exercises/{assignmentId:guid}", async (
            Guid planId,
            Guid dayId,
            Guid assignmentId,
            UpdateWorkoutPlanExerciseRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Verify workout plan exists
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent updating exercises in historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }
            // Step 2: Verify workout plan is editable
            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }

            // Step 3: Verify workout day belongs to the plan
            var day = await db.WorkoutPlanDays
                .FindAsync(new object[] { dayId }, cancellationToken);

            if (day is null || day.WorkoutPlanId != planId)
            {
                return Results.NotFound(new
                {
                    Error = "Workout day not found in this plan."
                });
            }

            // Step 4: Prevent exercise assignments on rest days
            if (day.IsRestDay)
            {
                return Results.BadRequest(new
                {
                    Error = "Cannot assign exercises to a rest day."
                });
            }

            // Step 5: Verify assignment belongs to the workout day
            var assignment = await db.WorkoutPlanExercises
                .FindAsync(new object[] { assignmentId }, cancellationToken);

            if (assignment is null || assignment.WorkoutPlanDayId != dayId)
            {
                return Results.NotFound(new
                {
                    Error = "Exercise assignment not found in this workout day."
                });
            }

            // Step 6: Validate request values
            if (request.ExerciseId == Guid.Empty ||
                request.ExerciseOrder < 1 ||
                request.Sets < 1 ||
                request.Sets > 20 ||
                request.Reps < 0 ||
                request.Reps > 500 ||
                request.RestSeconds < 0 ||
                request.RestSeconds > 3600 ||
                (request.DurationSeconds.HasValue &&
                    (request.DurationSeconds.Value < 1 ||
                     request.DurationSeconds.Value > 14400)) ||
                (request.Notes?.Length ?? 0) > 1000)
            {
                return Results.BadRequest(new
                {
                    Error = "Invalid exercise assignment values."
                });
            }

            // Step 7: Validate replacement exercise availability.
            // Existing exercise references can be retained even
            // when the exercise has subsequently been retired.
            if (assignment.ExerciseId != request.ExerciseId)
            {
                var replacementExercise = await db.Exercises
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        e => e.Id == request.ExerciseId,
                        cancellationToken);

                if (replacementExercise is null)
                {
                    return Results.NotFound(new
                    {
                        Error = "Exercise not found in Exercise Master."
                    });
                }

                if (!replacementExercise.IsActive ||
                    replacementExercise.ReviewStatus != "Approved")
                {
                    return Results.Conflict(new
                    {
                        Error = "Only active and approved exercises can be added to workout plans.",
                        Code = "EXERCISE_NOT_AVAILABLE"
                    });
                }
            }

            // Step 8: Check duplicate exercise order
            // Exclude the assignment currently being updated
            var orderExists =
                await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                    db.WorkoutPlanExercises,
                    e => e.WorkoutPlanDayId == dayId &&
                         e.ExerciseOrder == request.ExerciseOrder &&
                         e.Id != assignmentId,
                    cancellationToken);

            if (orderExists)
            {
                return Results.Conflict(new
                {
                    Error = "Exercise order already exists for this workout day."
                });
            }

            // Step 9: Update existing assignment
            assignment.ExerciseId = request.ExerciseId;
            assignment.ExerciseOrder = request.ExerciseOrder;
            assignment.Sets = request.Sets;
            assignment.Reps = request.Reps;
            assignment.RestSeconds = request.RestSeconds;
            assignment.DurationSeconds = request.DurationSeconds;
            assignment.Notes = request.Notes?.Trim() ?? string.Empty;

            // Step 10: Update parent workout plan timestamp
            plan.UpdatedAtUtc = DateTime.UtcNow;

            // Step 11: Save changes
            await db.SaveChangesAsync(cancellationToken);

            // Step 12: Return updated assignment
            return Results.Ok(new WorkoutPlanExerciseResponse
            {
                Id = assignment.Id,
                WorkoutPlanDayId = assignment.WorkoutPlanDayId,
                ExerciseId = assignment.ExerciseId,
                ExerciseOrder = assignment.ExerciseOrder,
                Sets = assignment.Sets,
                Reps = assignment.Reps,
                RestSeconds = assignment.RestSeconds,
                DurationSeconds = assignment.DurationSeconds,
                Notes = assignment.Notes
            });
        })
        .WithName("UpdateWorkoutPlanExercise").AddEndpointFilter<SerializableTransactionFilter>();
        // DELETE EXERCISE ASSIGNMENT FROM WORKOUT DAY
        group.MapDelete("/{planId:guid}/days/{dayId:guid}/exercises/{assignmentId:guid}", async (
            Guid planId,
            Guid dayId,
            Guid assignmentId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Verify workout plan exists
            var plan = await db.WorkoutPlans
                .FirstOrDefaultAsync(
                    p => p.Id == planId,
                    cancellationToken);

            if (plan is null)
            {
                return Results.NotFound();
            }

            // Prevent deleting exercises from historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }
            // Step 2: Verify workout plan is editable
            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(
                    "Workout plan cannot be modified in its current review status.");
            }

            // Step 3: Verify workout day belongs to the plan
            var day = await db.WorkoutPlanDays
                .FirstOrDefaultAsync(
                    d => d.Id == dayId && d.WorkoutPlanId == planId,
                    cancellationToken);

            if (day is null)
            {
                return Results.NotFound();
            }

            // Step 4: Verify assignment belongs to the workout day
            var assignment = await db.WorkoutPlanExercises
                .FirstOrDefaultAsync(
                    e => e.Id == assignmentId && e.WorkoutPlanDayId == dayId,
                    cancellationToken);

            if (assignment is null)
            {
                return Results.NotFound();
            }

            // Step 5: Delete only the workout exercise assignment
            db.WorkoutPlanExercises.Remove(assignment);

            // Step 6: Update parent workout plan timestamp
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 7: Return success without response body
            return Results.NoContent();
        })
        .WithName("DeleteWorkoutPlanExercise").AddEndpointFilter<SerializableTransactionFilter>();

        // REORDER EXERCISES WITHIN A WORKOUT DAY
        group.MapPut("/{planId:guid}/days/{dayId:guid}/exercises/reorder", async (
            Guid planId,
            Guid dayId,
            ReorderWorkoutPlanExercisesRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Verify workout plan exists
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent reordering exercises in historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }
            // Step 2: Verify workout plan is editable
            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }

            // Step 3: Verify workout day belongs to the plan
            var day = await db.WorkoutPlanDays
                .FindAsync(new object[] { dayId }, cancellationToken);

            if (day is null || day.WorkoutPlanId != planId)
            {
                return Results.NotFound(new
                {
                    Error = "Workout day not found in this plan."
                });
            }

            // Step 4: Prevent exercise reordering on rest days
            if (day.IsRestDay)
            {
                return Results.BadRequest(new
                {
                    Error = "Cannot reorder exercises on a rest day."
                });
            }

            // Step 5: Validate request
            if (request?.Exercises is null || request.Exercises.Count == 0)
            {
                return Results.BadRequest(new
                {
                    Error = "At least one exercise assignment is required."
                });
            }

            var requestedItems = request.Exercises;

            if (requestedItems.Any(x =>
                    x is null ||
                    x.AssignmentId == Guid.Empty ||
                    x.ExerciseOrder < 1))
            {
                return Results.BadRequest(new
                {
                    Error = "Invalid exercise reorder values."
                });
            }

            // Step 6: Prevent duplicate assignment IDs
            if (requestedItems
                .Select(x => x.AssignmentId)
                .Distinct()
                .Count() != requestedItems.Count)
            {
                return Results.BadRequest(new
                {
                    Error = "Duplicate exercise assignment IDs are not allowed."
                });
            }

            // Step 7: Validate consecutive positions starting from 1
            var requestedOrders = requestedItems
                .Select(x => x.ExerciseOrder)
                .OrderBy(x => x)
                .ToArray();

            var expectedOrders = Enumerable
                .Range(1, requestedItems.Count)
                .ToArray();

            if (!requestedOrders.SequenceEqual(expectedOrders))
            {
                return Results.BadRequest(new
                {
                    Error = "Exercise positions must be unique and consecutive starting from 1."
                });
            }

            // Step 8: Retrieve all assignments belonging to this workout day
            var assignments = await db.WorkoutPlanExercises
                .Where(x => x.WorkoutPlanDayId == dayId)
                .ToListAsync(cancellationToken);

            // Step 9: Require the complete assignment list
            var existingIds = assignments
                .Select(x => x.Id)
                .ToHashSet();

            var requestedIds = requestedItems
                .Select(x => x.AssignmentId)
                .ToHashSet();

            if (!existingIds.SetEquals(requestedIds))
            {
                return Results.BadRequest(new
                {
                    Error = "Reorder request must contain every exercise assignment belonging to this workout day."
                });
            }

            // Step 10: Start transaction
            // Transaction managed by SerializableTransactionFilter.

            // Step 11: Move assignments to temporary unused positions
            // Negative positions avoid collisions with existing positive positions.

            for (var i = 0; i < assignments.Count; i++)
            {
                assignments[i].ExerciseOrder = -(i + 1);
            }

            await db.SaveChangesAsync(cancellationToken);

            // Step 12: Apply requested exercise positions
            var requestedOrderById = requestedItems.ToDictionary(
                x => x.AssignmentId,
                x => x.ExerciseOrder);

            foreach (var assignment in assignments)
            {
                assignment.ExerciseOrder = requestedOrderById[assignment.Id];
            }

            // Step 13: Update parent plan timestamp
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 14: Commit transaction
            // Transaction committed by SerializableTransactionFilter.

            // Step 15: Return reordered assignments
            var response = assignments
                .OrderBy(x => x.ExerciseOrder)
                .Select(x => new WorkoutPlanExerciseResponse
                {
                    Id = x.Id,
                    WorkoutPlanDayId = x.WorkoutPlanDayId,
                    ExerciseId = x.ExerciseId,
                    ExerciseOrder = x.ExerciseOrder,
                    Sets = x.Sets,
                    Reps = x.Reps,
                    RestSeconds = x.RestSeconds,
                    DurationSeconds = x.DurationSeconds,
                    Notes = x.Notes
                })
                .ToList();

            return Results.Ok(response);
        })
        .WithName("ReorderWorkoutPlanExercises").AddEndpointFilter<SerializableTransactionFilter>();


        // GET WORKOUT PLAN DETAILS WITH DAYS AND EXERCISES
        group.MapGet("/{planId:guid}", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .AsNoTracking()
                .Where(p => p.Id == planId)
                .Select(p => new WorkoutPlanDetailResponse
                {
                    Id = p.Id,
                    Name = p.Name,
                    Description = p.Description,
                    GoalCode = p.GoalCode,
                    NutritionGoal = p.NutritionGoal,
                    DietType = p.DietType,
                    Cuisine = p.Cuisine,
                    ExperienceLevel = p.ExperienceLevel,
                    TrainingLocation = p.TrainingLocation,
                    DaysPerWeek = p.DaysPerWeek,
                    DurationWeeks = p.DurationWeeks,
                    IsActive = p.IsActive,
                    ReviewStatus = p.ReviewStatus,
                    RejectionReason = p.RejectionReason,
                    ReviewComment = p.ReviewComment,
                    CreatedAtUtc = p.CreatedAtUtc,
                    UpdatedAtUtc = p.UpdatedAtUtc,

                    Days = db.WorkoutPlanDays
                        .Where(d => d.WorkoutPlanId == p.Id)
                        .OrderBy(d => d.DayNumber)
                        .Select(d => new WorkoutPlanDayDetailResponse
                        {
                            Id = d.Id,
                            WorkoutPlanId = d.WorkoutPlanId,
                            DayNumber = d.DayNumber,
                            Name = d.Name,
                            Description = d.Description,
                            IsRestDay = d.IsRestDay,
                            EstimatedDurationMinutes = d.EstimatedDurationMinutes,

                            Exercises = db.WorkoutPlanExercises
                                .Where(e => e.WorkoutPlanDayId == d.Id)
                                .OrderBy(e => e.ExerciseOrder)
                                .Select(e => new WorkoutPlanExerciseDetailResponse
                                {
                                    Id = e.Id,
                                    WorkoutPlanDayId = e.WorkoutPlanDayId,
                                    ExerciseId = e.ExerciseId,
                                    ExerciseOrder = e.ExerciseOrder,
                                    Sets = e.Sets,
                                    Reps = e.Reps,
                                    RestSeconds = e.RestSeconds,
                                    DurationSeconds = e.DurationSeconds,
                                    Notes = e.Notes,

                                    ExerciseCode = db.Exercises
                                        .Where(x => x.Id == e.ExerciseId)
                                        .Select(x => x.Code)
                                        .FirstOrDefault() ?? string.Empty,

                                    ExerciseName = db.Exercises
                                        .Where(x => x.Id == e.ExerciseId)
                                        .Select(x => x.Name)
                                        .FirstOrDefault() ?? string.Empty
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            return Results.Ok(plan);
        })
        .WithName("GetWorkoutPlanDetails");



        // SUBMIT WORKOUT PLAN FOR REVIEW
        group.MapPost("/{planId:guid}/submit-for-review", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Find workout plan
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent submitting historical workout plan versions for review.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }
            // Step 2: Validate review status
            if (plan.ReviewStatus != "Draft" &&
                plan.ReviewStatus != "Rejected")
            {
                return Results.Conflict(new
                {
                    Error = "Only Draft or Rejected workout plans can be submitted for review."
                });
            }

            // Step 3: Validate active status
            if (!WorkoutPlanReviewWorkflowValidator.CanSubmitForReview(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.BadRequest(new
                {
                    Error = "Inactive workout plans cannot be submitted for review."
                });
            }

            // Step 4: Retrieve workout days
            var days = await db.WorkoutPlanDays
                .AsNoTracking()
                .Where(d => d.WorkoutPlanId == planId)
                .ToListAsync(cancellationToken);

            if (days.Count == 0)
            {
                return Results.BadRequest(new
                {
                    Error = "Workout plan must contain at least one workout day."
                });
            }

            // Step 5: Validate every non-rest day
            var workoutDayIds = days
                .Where(d => !d.IsRestDay)
                .Select(d => d.Id)
                .ToList();

            if (workoutDayIds.Count == 0)
            {
                return Results.BadRequest(new
                {
                    Error = "Workout plan must contain at least one training day."
                });
            }

            var daysWithExercises = await db.WorkoutPlanExercises
                .AsNoTracking()
                .Where(e => workoutDayIds.Contains(e.WorkoutPlanDayId))
                .Select(e => e.WorkoutPlanDayId)
                .Distinct()
                .ToListAsync(cancellationToken);

            if (workoutDayIds.Except(daysWithExercises).Any())
            {
                return Results.BadRequest(new
                {
                    Error = "Every non-rest workout day must contain at least one exercise."
                });
            }

            // Step 6: Update review status
            plan.ReviewStatus = "In Review";

            // Clear previous rejection reason after successful validation
            plan.RejectionReason = null;

            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 7: Return response
            return Results.Ok(new
            {
                plan.Id,
                plan.Name,
                plan.ReviewStatus,
                plan.IsActive,
                plan.UpdatedAtUtc,
                Message = "Workout plan submitted for review successfully."
            });
        })
        .WithName("SubmitWorkoutPlanForReview").AddEndpointFilter<SerializableTransactionFilter>();

        // APPROVE WORKOUT PLAN
        group.MapPost("/{planId:guid}/approve", async (
            Guid planId,
            ReviewCommentRequest? request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Find workout plan
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            // Prevent approving historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            // Step 2: Validate review status
            if (plan.ReviewStatus != "In Review")
            {
                return Results.Conflict(new
                {
                    Error = "Only workout plans under review can be approved."
                });
            }

            // Step 3: Validate active status
            if (!WorkoutPlanReviewWorkflowValidator.CanApprove(
                    plan.ReviewStatus,
                    plan.IsActive))
            {
                return Results.BadRequest(new
                {
                    Error = "Inactive workout plans cannot be approved."
                });
            }

            // Step 4: Approve workout plan
            var comment = request?.Comment?.Trim();
            if (comment?.Length > 1000)
            {
                return Results.BadRequest(new { Error = "Review comments cannot exceed 1000 characters." });
            }

            plan.ReviewComment = comment;
            plan.ReviewStatus = "Approved";
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 5: Return response
            return Results.Ok(new
            {
                plan.Id,
                plan.Name,
                plan.ReviewStatus,
                plan.IsActive,
                plan.UpdatedAtUtc,
                Message = "Workout plan approved successfully."
            });
        })
        .WithName("ApproveWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // REJECT WORKOUT PLAN
        group.MapPost("/{planId:guid}/reject", async (
            Guid planId,
            RejectWorkoutPlanRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent rejecting historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            if (!WorkoutPlanReviewWorkflowValidator.CanReject(
                    plan.ReviewStatus))
            {
                return Results.Conflict(new
                {
                    Error = "Only workout plans under review can be rejected."
                });
            }

            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                return Results.BadRequest(new
                {
                    Error = "A rejection reason is required."
                });
            }

            if (request.Reason.Trim().Length > 1000)
            {
                return Results.BadRequest(new
                {
                    Error = "Rejection reason cannot exceed 1000 characters."
                });
            }

            plan.ReviewStatus = "Rejected";

            plan.RejectionReason = request.Reason.Trim();
            plan.ReviewComment = plan.RejectionReason;
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                plan.Id,
                plan.Name,
                plan.ReviewStatus,
                plan.RejectionReason,
                plan.UpdatedAtUtc,
                Message = "Workout plan rejected successfully."
            });
        })
        .WithName("RejectWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // RETURN WORKOUT PLAN FOR CORRECTION
        group.MapPost("/{planId:guid}/request-correction", async (
            Guid planId,
            ReviewCommentRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent rejecting historical workout plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            if (!WorkoutPlanReviewWorkflowValidator.CanReject(
                    plan.ReviewStatus))
            {
                return Results.Conflict(new
                {
                    Error = "Only workout plans under review can be returned for correction."
                });
            }

            if (string.IsNullOrWhiteSpace(request.Comment))
            {
                return Results.BadRequest(new
                {
                    Error = "A correction comment is required."
                });
            }

            if (request.Comment.Trim().Length > 1000)
            {
                return Results.BadRequest(new
                {
                    Error = "Review comments cannot exceed 1000 characters."
                });
            }

            plan.ReviewStatus = "Draft";

            plan.RejectionReason = null;
            plan.ReviewComment = request.Comment.Trim();
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                plan.Id,
                plan.Name,
                plan.ReviewStatus,
                plan.ReviewComment,
                plan.UpdatedAtUtc,
                Message = "Workout plan returned for correction."
            });
        })
        .WithName("RequestWorkoutPlanCorrection").AddEndpointFilter<SerializableTransactionFilter>();

        // REORDER WORKOUT DAYS WITHIN A WORKOUT PLAN
        group.MapPut("/{planId:guid}/days/reorder", async (
            Guid planId,
            ReorderWorkoutPlanDaysRequest request,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Verify workout plan exists
            var plan = await db.WorkoutPlans.FindAsync(
                new object[] { planId },
                cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }
            // Prevent reordering workout days in historical plan versions.
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }
            // Step 2: Verify workout plan is editable
            if (await HasMemberAssignmentsAsync(db, planId, cancellationToken)) { return Results.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

            if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
            {
                return Results.Conflict(new
                {
                    Error = "Only active Draft or Rejected workout plans can be edited."
                });
            }

            // Step 3: Validate request
            if (request?.Days is null || request.Days.Count == 0)
            {
                return Results.BadRequest(new
                {
                    Error = "At least one workout day is required."
                });
            }

            var requestedDays = request.Days;

            // Step 4: Validate day IDs and day numbers
            if (requestedDays.Any(x =>
                x is null ||
                x.DayId == Guid.Empty ||
                x.DayNumber < 1))
            {
                return Results.BadRequest(new
                {
                    Error = "Invalid workout day reorder values."
                });
            }

            // Step 5: Reject duplicate workout day IDs
            if (requestedDays
                .Select(x => x.DayId)
                .Distinct()
                .Count() != requestedDays.Count)
            {
                return Results.BadRequest(new
                {
                    Error = "Duplicate workout day IDs are not allowed."
                });
            }

            // Step 6: Verify day numbers are consecutive
            var requestedNumbers = requestedDays
                .Select(x => x.DayNumber)
                .OrderBy(x => x)
                .ToArray();

            var expectedNumbers = Enumerable
                .Range(1, requestedDays.Count)
                .ToArray();

            if (!requestedNumbers.SequenceEqual(expectedNumbers))
            {
                return Results.BadRequest(new
                {
                    Error = "Workout day numbers must be unique and consecutive starting from 1."
                });
            }

            // Step 7: Retrieve existing workout days
            var days = await db.WorkoutPlanDays
                .Where(x => x.WorkoutPlanId == planId)
                .ToListAsync(cancellationToken);

            // Step 8: Ensure all workout days belong to this plan
            var existingIds = days
                .Select(x => x.Id)
                .ToHashSet();

            var requestedIds = requestedDays
                .Select(x => x.DayId)
                .ToHashSet();

            if (!existingIds.SetEquals(requestedIds))
            {
                return Results.BadRequest(new
                {
                    Error = "Reorder request must contain every workout day belonging to this workout plan."
                });
            }

            // Step 9: Begin transaction
            // Transaction managed by SerializableTransactionFilter.

            // Step 10: Assign temporary negative positions
            // This prevents collisions with the unique index
            // (WorkoutPlanId, DayNumber).
            for (var i = 0; i < days.Count; i++)
            {
                days[i].DayNumber = -(i + 1);
            }

            await db.SaveChangesAsync(cancellationToken);

            // Step 11: Apply requested day numbers
            var requestedNumberById = requestedDays
                .ToDictionary(x => x.DayId, x => x.DayNumber);

            foreach (var day in days)
            {
                day.DayNumber = requestedNumberById[day.Id];
            }

            // Step 12: Update workout plan timestamp
            plan.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            // Step 13: Commit transaction
            // Transaction committed by SerializableTransactionFilter.

            // Step 14: Return updated workout days
            var response = days
                .OrderBy(x => x.DayNumber)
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
                .ToList();

            return Results.Ok(response);
        })
        .WithName("ReorderWorkoutPlanDays").AddEndpointFilter<SerializableTransactionFilter>();

        // ACTIVATE WORKOUT PLAN
        group.MapPatch("/{planId:guid}/activate", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Step 1: Find workout plan
            var plan = await db.WorkoutPlans
                .FindAsync(new object[] { planId }, cancellationToken);

            // Verify workout plan exists
            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            // Prevent activating historical workout plan versions
            if (!plan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Historical workout plan versions cannot be modified."
                });
            }

            // Prevent activating an already active workout plan
            if (plan.IsActive)
            {
                return Results.Conflict(new
                {
                    Error = "Workout plan is already active."
                });
            }

                if (!await db.WorkoutPlanDays.AnyAsync(day => day.WorkoutPlanId == planId, cancellationToken))
            {
                return Results.Conflict(new { Error = "Add at least one workout day before activating the plan." });
            }

        // Step 3: Activate workout plan
            plan.IsActive = true;

            // Step 4: Update modification timestamp
            plan.UpdatedAtUtc = DateTime.UtcNow;

            // Step 5: Save changes
            await db.SaveChangesAsync(cancellationToken);

            // Step 6: Return activation result
            return Results.Ok(new
            {
                plan.Id,
                plan.IsActive,
                plan.UpdatedAtUtc
            });
        })
        .WithName("ActivateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();
        // DUPLICATE WORKOUT PLAN
        group.MapPost("/{planId:guid}/duplicate", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            var sourcePlan = await db.WorkoutPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == planId, cancellationToken);

            if (sourcePlan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            var sourceDays = await db.WorkoutPlanDays
                .AsNoTracking()
                .Where(d => d.WorkoutPlanId == planId)
                .OrderBy(d => d.DayNumber)
                .ToListAsync(cancellationToken);

            var sourceDayIds = sourceDays.Select(d => d.Id).ToList();

            var sourceExercises = await db.WorkoutPlanExercises
                .AsNoTracking()
                .Where(e => sourceDayIds.Contains(e.WorkoutPlanDayId))
                .OrderBy(e => e.ExerciseOrder)
                .ToListAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var duplicatePlanId = Guid.NewGuid();

            var duplicatePlan = new WorkoutPlan
            {
                Id = duplicatePlanId,

                VersionNumber = 1,
                VersionGroupId = duplicatePlanId,
                PreviousVersionId = null,
                IsLatestVersion = true,

                Name = sourcePlan.Name.Length > 193
                                ? sourcePlan.Name[..193] + " (Copy)"
                    : sourcePlan.Name + " (Copy)",
                Description = sourcePlan.Description,
                GoalCode = sourcePlan.GoalCode,
                NutritionGoal = sourcePlan.NutritionGoal,
                DietType = sourcePlan.DietType,
                Cuisine = sourcePlan.Cuisine,
                ExperienceLevel = sourcePlan.ExperienceLevel,
                TrainingLocation = sourcePlan.TrainingLocation,
                DaysPerWeek = sourcePlan.DaysPerWeek,
                DurationWeeks = sourcePlan.DurationWeeks,
                IsActive = true,
                ReviewStatus = "Draft",
                RejectionReason = null,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            // Transaction managed by SerializableTransactionFilter.

            db.WorkoutPlans.Add(duplicatePlan);

            foreach (var sourceDay in sourceDays)
            {
                var duplicateDay = new WorkoutPlanDay
                {
                    Id = Guid.NewGuid(),
                    WorkoutPlanId = duplicatePlan.Id,
                    DayNumber = sourceDay.DayNumber,
                    Name = sourceDay.Name,
                    Description = sourceDay.Description,
                    IsRestDay = sourceDay.IsRestDay,
                    EstimatedDurationMinutes = sourceDay.EstimatedDurationMinutes
                };

                db.WorkoutPlanDays.Add(duplicateDay);

                foreach (var sourceExercise in sourceExercises
                    .Where(e => e.WorkoutPlanDayId == sourceDay.Id))
                {
                    var duplicateExercise = new WorkoutPlanExercise
                    {
                        Id = Guid.NewGuid(),
                        WorkoutPlanDayId = duplicateDay.Id,
                        ExerciseId = sourceExercise.ExerciseId,
                        ExerciseOrder = sourceExercise.ExerciseOrder,
                        Sets = sourceExercise.Sets,
                        Reps = sourceExercise.Reps,
                        RestSeconds = sourceExercise.RestSeconds,
                        DurationSeconds = sourceExercise.DurationSeconds,
                        Notes = sourceExercise.Notes
                    };

                    db.WorkoutPlanExercises.Add(duplicateExercise);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            // Transaction committed by SerializableTransactionFilter.

            return Results.Created(
                $"/api/admin/workout-plans/{duplicatePlan.Id}",
                new WorkoutPlanResponse
                {
                    Id = duplicatePlan.Id,
                    Name = duplicatePlan.Name,
                    Description = duplicatePlan.Description,
                    GoalCode = duplicatePlan.GoalCode,
                    NutritionGoal = duplicatePlan.NutritionGoal,
                    DietType = duplicatePlan.DietType,
                    Cuisine = duplicatePlan.Cuisine,
                    ExperienceLevel = duplicatePlan.ExperienceLevel,
                    TrainingLocation = duplicatePlan.TrainingLocation,
                    DaysPerWeek = duplicatePlan.DaysPerWeek,
                    DurationWeeks = duplicatePlan.DurationWeeks,
                    IsActive = duplicatePlan.IsActive,
                    ReviewStatus = duplicatePlan.ReviewStatus,
                    RejectionReason = duplicatePlan.RejectionReason,
                    CreatedAtUtc = duplicatePlan.CreatedAtUtc,
                    UpdatedAtUtc = duplicatePlan.UpdatedAtUtc
                });
        })
        .WithName("DuplicateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // CREATE NEW WORKOUT PLAN VERSION
        group.MapPost("/{planId:guid}/versions", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Serializable isolation protects version numbering
            // when multiple requests execute concurrently.
            // Transaction managed by SerializableTransactionFilter.

            var sourcePlan = await db.WorkoutPlans
                .FirstOrDefaultAsync(
                    p => p.Id == planId,
                    cancellationToken);

            if (sourcePlan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            if (!sourcePlan.IsLatestVersion)
            {
                return Results.Conflict(new
                {
                    Error = "Only the latest workout plan version can be versioned."
                });
            }

            var latestVersionNumber = await db.WorkoutPlans
                .Where(p => p.VersionGroupId == sourcePlan.VersionGroupId)
                .MaxAsync(p => p.VersionNumber, cancellationToken);

            if (sourcePlan.VersionNumber != latestVersionNumber)
            {
                return Results.Conflict(new
                {
                    Error = "The selected workout plan is not the latest version."
                });
            }

            if (latestVersionNumber == int.MaxValue)
            {
                return Results.Conflict(new
                {
                    Error = "Maximum workout plan version number reached."
                });
            }

            var sourceDays = await db.WorkoutPlanDays
                .AsNoTracking()
                .Where(d => d.WorkoutPlanId == sourcePlan.Id)
                .OrderBy(d => d.DayNumber)
                .ToListAsync(cancellationToken);

            var sourceDayIds = sourceDays
                .Select(d => d.Id)
                .ToList();

            var sourceExercises = await db.WorkoutPlanExercises
                .AsNoTracking()
                .Where(e => sourceDayIds.Contains(e.WorkoutPlanDayId))
                .OrderBy(e => e.ExerciseOrder)
                .ToListAsync(cancellationToken);

            var now = DateTime.UtcNow;

            var newPlan = new WorkoutPlan
            {
                Id = Guid.NewGuid(),

                Name = sourcePlan.Name,
                Description = sourcePlan.Description,
                GoalCode = sourcePlan.GoalCode,
                NutritionGoal = sourcePlan.NutritionGoal,
                DietType = sourcePlan.DietType,
                Cuisine = sourcePlan.Cuisine,
                ExperienceLevel = sourcePlan.ExperienceLevel,
                TrainingLocation = sourcePlan.TrainingLocation,
                DaysPerWeek = sourcePlan.DaysPerWeek,
                DurationWeeks = sourcePlan.DurationWeeks,

                VersionNumber = latestVersionNumber + 1,
                VersionGroupId = sourcePlan.VersionGroupId,
                PreviousVersionId = sourcePlan.Id,
                IsLatestVersion = true,

                IsActive = true,
                ReviewStatus = "Draft",
                RejectionReason = null,

                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            sourcePlan.IsLatestVersion = false;
            sourcePlan.UpdatedAtUtc = now;

            db.WorkoutPlans.Add(newPlan);

            foreach (var sourceDay in sourceDays)
            {
                var newDay = new WorkoutPlanDay
                {
                    Id = Guid.NewGuid(),
                    WorkoutPlanId = newPlan.Id,
                    DayNumber = sourceDay.DayNumber,
                    Name = sourceDay.Name,
                    Description = sourceDay.Description,
                    IsRestDay = sourceDay.IsRestDay,
                    EstimatedDurationMinutes =
                        sourceDay.EstimatedDurationMinutes
                };

                db.WorkoutPlanDays.Add(newDay);

                foreach (var sourceExercise in sourceExercises
                    .Where(e => e.WorkoutPlanDayId == sourceDay.Id))
                {
                    var newExercise = new WorkoutPlanExercise
                    {
                        Id = Guid.NewGuid(),
                        WorkoutPlanDayId = newDay.Id,
                        ExerciseId = sourceExercise.ExerciseId,
                        ExerciseOrder = sourceExercise.ExerciseOrder,
                        Sets = sourceExercise.Sets,
                        Reps = sourceExercise.Reps,
                        RestSeconds = sourceExercise.RestSeconds,
                        DurationSeconds = sourceExercise.DurationSeconds,
                        Notes = sourceExercise.Notes
                    };

                    db.WorkoutPlanExercises.Add(newExercise);
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            // Transaction committed by SerializableTransactionFilter.

            return Results.Created(
                $"/api/admin/workout-plans/{newPlan.Id}",
                new
                {
                    newPlan.Id,
                    newPlan.Name,
                    newPlan.VersionNumber,
                    newPlan.VersionGroupId,
                    newPlan.PreviousVersionId,
                    newPlan.IsLatestVersion,
                    newPlan.IsActive,
                    newPlan.ReviewStatus,
                    newPlan.RejectionReason,
                    newPlan.CreatedAtUtc,
                    newPlan.UpdatedAtUtc
                });
        })
        .WithName("CreateWorkoutPlanVersion").AddEndpointFilter<SerializableTransactionFilter>();

        // GET WORKOUT PLAN VERSION HISTORY
        group.MapGet("/{planId:guid}/versions", async (
            Guid planId,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            // Find the requested workout plan
            var plan = await db.WorkoutPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.Id == planId,
                    cancellationToken);

            if (plan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            // Retrieve all versions in the same group
            var versions = await db.WorkoutPlans
                .AsNoTracking()
                .Where(p => p.VersionGroupId == plan.VersionGroupId)
                .OrderByDescending(p => p.VersionNumber)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.VersionNumber,
                    p.VersionGroupId,
                    p.PreviousVersionId,
                    p.IsLatestVersion,
                    p.IsActive,
                    p.ReviewStatus,
                    p.CreatedAtUtc,
                    p.UpdatedAtUtc
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new
            {
                PlanId = planId,
                VersionGroupId = plan.VersionGroupId,
                TotalVersions = versions.Count,
                Versions = versions
            });
        })
        .WithName("GetWorkoutPlanVersionHistory");

        // GET A SPECIFIC WORKOUT PLAN VERSION
        group.MapGet("/{planId:guid}/versions/{versionNumber:int}", async (
            Guid planId,
            int versionNumber,
            FitnessPlatformDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (versionNumber < 1)
            {
                return Results.BadRequest(new
                {
                    Error = "Version number must be greater than zero."
                });
            }

            var sourcePlan = await db.WorkoutPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.Id == planId,
                    cancellationToken);

            if (sourcePlan is null)
            {
                return Results.NotFound(new
                {
                    Error = "Workout plan not found."
                });
            }

            var version = await db.WorkoutPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.VersionGroupId == sourcePlan.VersionGroupId
                         && p.VersionNumber == versionNumber,
                    cancellationToken);

            if (version is null)
            {
                return Results.NotFound(new
                {
                    Error = $"Workout plan version {versionNumber} not found."
                });
            }

            var days = await db.WorkoutPlanDays
                .AsNoTracking()
                .Where(d => d.WorkoutPlanId == version.Id)
                .OrderBy(d => d.DayNumber)
                .Select(d => new
                {
                    d.Id,
                    d.WorkoutPlanId,
                    d.DayNumber,
                    d.Name,
                    d.Description,
                    d.IsRestDay,
                    d.EstimatedDurationMinutes
                })
                .ToListAsync(cancellationToken);

            var dayIds = days.Select(d => d.Id).ToList();

            var exercises = await db.WorkoutPlanExercises
                .AsNoTracking()
                .Where(e => dayIds.Contains(e.WorkoutPlanDayId))
                .OrderBy(e => e.ExerciseOrder)
                .Select(e => new
                {
                    e.Id,
                    e.WorkoutPlanDayId,
                    e.ExerciseId,
                    e.ExerciseOrder,
                    e.Sets,
                    e.Reps,
                    e.RestSeconds,
                    e.DurationSeconds,
                    e.Notes
                })
                .ToListAsync(cancellationToken);

            var responseDays = days.Select(day => new
            {
                day.Id,
                day.WorkoutPlanId,
                day.DayNumber,
                day.Name,
                day.Description,
                day.IsRestDay,
                day.EstimatedDurationMinutes,

                Exercises = exercises
                    .Where(e => e.WorkoutPlanDayId == day.Id)
                    .ToList()
            }).ToList();

            return Results.Ok(new
            {
                version.Id,
                version.Name,
                version.Description,
                version.GoalCode,
                version.ExperienceLevel,
                version.TrainingLocation,
                version.DaysPerWeek,
                version.DurationWeeks,

                version.VersionNumber,
                version.VersionGroupId,
                version.PreviousVersionId,
                version.IsLatestVersion,

                version.IsActive,
                version.ReviewStatus,
                version.RejectionReason,
                version.CreatedAtUtc,
                version.UpdatedAtUtc,

                Days = responseDays
            });
        })
               .WithName("GetWorkoutPlanSpecificVersion");

        return app;
    }

    private static async Task<bool> HasMemberAssignmentsAsync(
        FitnessPlatformDbContext db,
        Guid workoutPlanId,
        CancellationToken cancellationToken)
    {
        return await db.MemberWorkoutPlanAssignments
            .AsNoTracking()
            .AnyAsync(
                x => x.WorkoutPlanId == workoutPlanId,
                cancellationToken);
    }
}
