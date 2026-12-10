using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public sealed class AdminTrainingEditor(IAdminTrainingStore store, ExerciseCatalogLibraryService catalog)
{
    public async Task<AdminTrainingResult> CreateWorkoutPlanAsync(
        CreateWorkoutPlanRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.GoalCode) ||
            string.IsNullOrWhiteSpace(request.ExperienceLevel) ||
            string.IsNullOrWhiteSpace(request.TrainingLocation))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Name, GoalCode, ExperienceLevel and TrainingLocation are required."
            });
        }

        if (request.Name.Trim().Length > 200 ||
            (request.Description?.Length ?? 0) > 2000 ||
            request.GoalCode.Trim().Length > 50 ||
            !WorkoutPlanDraft.ValidNutrition(request.NutritionGoal, request.DietType, request.Cuisine) ||
            request.ExperienceLevel.Trim().Length > 50 ||
            request.TrainingLocation.Trim().Length > 50)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "One or more fields exceed the allowed length."
            });
        }

        if (request.DaysPerWeek < 1 ||
            request.DaysPerWeek > 7)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "DaysPerWeek must be between 1 and 7."
            });
        }

        if (request.DurationWeeks < 1 ||
            request.DurationWeeks > 52)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "DurationWeeks must be between 1 and 52."
            });
        }

        if (request.Days is { } days)
        {
            if (days.Count is < 1 or > 7 || days.Any(x => x is null || !WorkoutPlanDraft.ValidInitialDay(x)) ||
                !days.Any(x => !x.IsRestDay) ||
                days.Select(x => x.DayNumber).Distinct().Count() != days.Count)
            {
                return AdminTrainingResult.BadRequest(new
                {
                    Error = "Provide valid, uniquely numbered workout days, including at least one training day with exercises."
                });
            }

            var exerciseIds = days.SelectMany(x => x.Exercises ?? []).Select(x => x.ExerciseId).Distinct().ToList();
            if (!await catalog.AreAvailableAsync(exerciseIds, cancellationToken))
            {
                return AdminTrainingResult.BadRequest(new { Error = "Choose only active and approved exercises." });
            }
        }

        var now = DateTime.UtcNow;
        var newPlanId = Guid.NewGuid();

        var plan = new WorkoutPlan
        {
            CoverPhoto = FitnessPlatform.Contracts.Exercises.PhotoReference.Display(request.CoverPhoto),
            Id = newPlanId,

            VersionNumber = 1,
            VersionGroupId = newPlanId,
            PreviousVersionId = null,
            IsLatestVersion = true,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? string.Empty,
            GoalCode = request.GoalCode.Trim(),
            NutritionGoal = WorkoutPlanDraft.OptionalText(request.NutritionGoal),
            DietType = WorkoutPlanDraft.OptionalText(request.DietType),
            Cuisine = WorkoutPlanDraft.OptionalText(request.Cuisine),
            ExperienceLevel = request.ExperienceLevel.Trim(),
            TrainingLocation = request.TrainingLocation.Trim(),
            DaysPerWeek = request.DaysPerWeek,
            DurationWeeks = request.DurationWeeks,
            IsActive = true,
            ReviewStatus = "Draft",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        store.AddPlan(plan, []);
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
                store.AddDay(day);
                store.AddExercises(WorkoutPlanDraft.BuildExercises(day.Id, initial.Exercises));
            }
        }

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.CreatedPlan(plan.Id,
            new WorkoutPlanResponse
            {
                Id = plan.Id,
               Name = plan.Name,               CoverPhoto = plan.CoverPhoto,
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
    }

    public async Task<AdminTrainingResult> UpdateWorkoutPlanAsync(
        Guid planId,
        UpdateWorkoutPlanRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        // Prevent modifications to historical workout plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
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
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Name, GoalCode, ExperienceLevel and TrainingLocation are required."
            });
        }

        if (request.Name.Trim().Length > 200 ||
            (request.Description?.Length ?? 0) > 2000 ||
            request.GoalCode.Trim().Length > 50 ||
            !WorkoutPlanDraft.ValidNutrition(request.NutritionGoal, request.DietType, request.Cuisine) ||
            request.ExperienceLevel.Trim().Length > 50 ||
            request.TrainingLocation.Trim().Length > 50)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "One or more fields exceed the allowed length."
            });
        }

        if (request.DaysPerWeek < 1 ||
            request.DaysPerWeek > 7)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "DaysPerWeek must be between 1 and 7."
            });
        }

        if (request.DurationWeeks < 1 ||
            request.DurationWeeks > 52)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "DurationWeeks must be between 1 and 52."
            });
        }

        if (request.ExpectedRevision is long revision && revision != plan.UpdatedAtUtc.Ticks)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "This draft changed after you opened it. Reload the plan before saving again."
            });
        }

        plan.Name = request.Name.Trim();
        if (request.CoverPhoto is not null) plan.CoverPhoto = FitnessPlatform.Contracts.Exercises.PhotoReference.Display(request.CoverPhoto);
        plan.Description = request.Description?.Trim() ?? string.Empty;
        plan.GoalCode = request.GoalCode.Trim();
        if (request.NutritionGoal is not null) plan.NutritionGoal = WorkoutPlanDraft.OptionalText(request.NutritionGoal);
        if (request.DietType is not null) plan.DietType = WorkoutPlanDraft.OptionalText(request.DietType);
        if (request.Cuisine is not null) plan.Cuisine = WorkoutPlanDraft.OptionalText(request.Cuisine);
        plan.ExperienceLevel = request.ExperienceLevel.Trim();
        plan.TrainingLocation = request.TrainingLocation.Trim();
        plan.DaysPerWeek = request.DaysPerWeek;
        plan.DurationWeeks = request.DurationWeeks;
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.Ok(new WorkoutPlanResponse
        {
            Id = plan.Id,
            Name = plan.Name,            CoverPhoto = plan.CoverPhoto,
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
    }

    public async Task<AdminTrainingResult> AddWorkoutPlanDayAsync(
        Guid planId,
        CreateWorkoutPlanDayRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        // Prevent adding workout days to historical plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        // An inactive empty draft must be able to add its first day before it can be activated.
        var canAddDay = WorkoutPlanReviewWorkflowValidator.CanEdit(plan.ReviewStatus, plan.IsActive);
        if (!canAddDay && !plan.IsActive && WorkoutPlanReviewWorkflowValidator.CanEdit(plan.ReviewStatus, true))
        {
            canAddDay = !await store.HasPlanDaysAsync(planId, cancellationToken);
        }

        if (!canAddDay)
        {
            return AdminTrainingResult.Conflict(new { Error = "Only active Draft or Rejected workout plans can be edited." });
        }

        if (request.DayNumber < 1 ||
            request.DayNumber > 7)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "DayNumber must be between 1 and 7."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Name) ||
            request.Name.Trim().Length > 150 ||
            (request.Description?.Length ?? 0) > 1000)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Invalid workout day name or description."
            });
        }

        if (request.EstimatedDurationMinutes.HasValue &&
            (request.EstimatedDurationMinutes.Value < 0 ||
             request.EstimatedDurationMinutes.Value > 300))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Estimated duration must be between 0 and 300 minutes."
            });
        }


        var exists = await store.HasDayNumberAsync(planId, request.DayNumber, null, cancellationToken);


        if (exists)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "This day already exists in the workout plan."
            });
        }

        if (request.Exercises is { } exercises)
        {
            if (request.IsRestDay ? exercises.Count != 0 : exercises.Count == 0)
            {
                return AdminTrainingResult.BadRequest(new
                {
                    Error = request.IsRestDay ? "Rest days cannot contain exercises." : "Add at least one exercise to the training day."
                });
            }

            if (exercises.Any(x => x is null || !WorkoutPlanDraft.ValidInitialExercise(x)) ||
                exercises.Select(x => x.ExerciseId).Distinct().Count() != exercises.Count ||
                exercises.Select(x => x.ExerciseOrder).Distinct().Count() != exercises.Count)
            {
                return AdminTrainingResult.BadRequest(new { Error = "Enter valid values and choose a different exercise for each row." });
            }

            if (exercises.Count > 0)
            {
                var ids = exercises.Select(x => x.ExerciseId).ToList();
                if (!await catalog.AreAvailableAsync(ids, cancellationToken))
                {
                    return AdminTrainingResult.BadRequest(new { Error = "Choose only active and approved exercises." });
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

        store.AddDay(day);
        store.AddExercises(WorkoutPlanDraft.BuildExercises(day.Id, request.Exercises));
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.CreatedChild(planId, $"/days/{day.Id}",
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
    }

    public async Task<AdminTrainingResult> UpdateWorkoutPlanDayAsync(
        Guid planId,
        Guid dayId,
        UpdateWorkoutPlanDayRequest request,
        CancellationToken cancellationToken)
    {
        // Verify workout plan exists
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        // Prevent updates to workout days in historical plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        // Verify workout plan can be edited
        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active Draft or Rejected workout plans can be edited."
            });
        }

        // Verify workout day exists and belongs to plan
        var day = await store.FindDayAsync(dayId, cancellationToken);

        if (day is null || day.WorkoutPlanId != planId)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout day not found."
            });
        }

        // Validate day number
        if (request.DayNumber < 1 || request.DayNumber > 7)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "DayNumber must be between 1 and 7."
            });
        }

        // Validate name and description
        if (string.IsNullOrWhiteSpace(request.Name) ||
            request.Name.Trim().Length > 150 ||
            (request.Description?.Length ?? 0) > 1000)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Invalid workout day name or description."
            });
        }

        // Validate estimated duration
        if (request.EstimatedDurationMinutes.HasValue &&
            (request.EstimatedDurationMinutes.Value < 0 ||
             request.EstimatedDurationMinutes.Value > 300))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Estimated duration must be between 0 and 300 minutes."
            });
        }

        // Prevent duplicate day numbers
        var duplicateExists = await store.HasDayNumberAsync(planId, request.DayNumber, dayId, cancellationToken);

        if (duplicateExists)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "This day already exists in the workout plan."
            });
        }

        // Update workout day
        day.DayNumber = request.DayNumber;
        day.Name = request.Name.Trim();
        day.Description = request.Description?.Trim() ?? string.Empty;
        day.IsRestDay = request.IsRestDay;
        day.EstimatedDurationMinutes =
            request.EstimatedDurationMinutes;

        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        // Return updated workout day
        return AdminTrainingResult.Ok(new WorkoutPlanDayResponse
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
    }

    public async Task<AdminTrainingResult> DeleteWorkoutPlanDayAsync(
        Guid planId,
        Guid dayId,
        CancellationToken cancellationToken)
    {
        // Verify workout plan exists
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }



        // Prevent deletion of workout days from historical plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        // Verify workout plan can be edited
        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active Draft or Rejected workout plans can be edited."
            });
        }

        // Verify workout day exists and belongs to plan
        var day = await store.FindDayAsync(dayId, cancellationToken);

        if (day is null || day.WorkoutPlanId != planId)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout day not found."
            });
        }

        // Delete workout day
        // Related exercise assignments are deleted through EF Core cascade behavior.
        store.RemoveDay(day);

        // Update parent workout plan timestamp
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        // Return successful deletion
        return AdminTrainingResult.NoContent();
    }

    public async Task<AdminTrainingResult> AddWorkoutPlanExerciseAsync(
        Guid planId,
        Guid dayId,
        AddWorkoutPlanExerciseRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        // Prevent adding exercises to historical workout plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active Draft or Rejected workout plans can be edited."
            });
        }


        var day = await store.FindDayAsync(dayId, cancellationToken);

        if (day is null || day.WorkoutPlanId != planId)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout day not found in this plan."
            });
        }

        if (day.IsRestDay)
        {
            return AdminTrainingResult.BadRequest(new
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
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Invalid exercise assignment values."
            });
        }

        // Verify that the exercise exists in Exercise Master.
        var exercise = await catalog.GetAvailabilityAsync(request.ExerciseId, cancellationToken);

        if (exercise == ExerciseAvailability.Missing)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Exercise not found in Exercise Master."
            });
        }

        // Only active and approved exercises can be added
        // to new workout plan content.
        if (exercise != ExerciseAvailability.Available)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active and approved exercises can be added to workout plans.",
                Code = "EXERCISE_NOT_AVAILABLE"
            });
        }

        var orderExists =
            await store.HasExerciseOrderAsync(dayId, request.ExerciseOrder, null, cancellationToken);

        if (orderExists)
        {
            return AdminTrainingResult.Conflict(new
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

        store.AddExercise(assignment);
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.CreatedChild(planId, $"/days/{dayId}/exercises/{assignment.Id}",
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
    }

    public async Task<AdminTrainingResult> UpdateWorkoutPlanExerciseAsync(
        Guid planId,
        Guid dayId,
        Guid assignmentId,
        UpdateWorkoutPlanExerciseRequest request,
        CancellationToken cancellationToken)
    {
        // Verify workout plan exists
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        // Prevent updating exercises in historical workout plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }
        // Verify workout plan is editable
        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active Draft or Rejected workout plans can be edited."
            });
        }

        // Verify workout day belongs to the plan
        var day = await store.FindDayAsync(dayId, cancellationToken);

        if (day is null || day.WorkoutPlanId != planId)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout day not found in this plan."
            });
        }

        // Prevent exercise assignments on rest days
        if (day.IsRestDay)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Cannot assign exercises to a rest day."
            });
        }

        // Verify assignment belongs to the workout day
        var assignment = await store.FindExerciseAsync(assignmentId, cancellationToken);

        if (assignment is null || assignment.WorkoutPlanDayId != dayId)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Exercise assignment not found in this workout day."
            });
        }

        // Validate request values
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
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Invalid exercise assignment values."
            });
        }

        // Validate replacement exercise availability.
        // Existing exercise references can be retained even
        // when the exercise has subsequently been retired.
        if (assignment.ExerciseId != request.ExerciseId)
        {
            var replacementExercise = await catalog.GetAvailabilityAsync(request.ExerciseId, cancellationToken);

            if (replacementExercise == ExerciseAvailability.Missing)
            {
                return AdminTrainingResult.NotFound(new
                {
                    Error = "Exercise not found in Exercise Master."
                });
            }

            if (replacementExercise != ExerciseAvailability.Available)
            {
                return AdminTrainingResult.Conflict(new
                {
                    Error = "Only active and approved exercises can be added to workout plans.",
                    Code = "EXERCISE_NOT_AVAILABLE"
                });
            }
        }

        // Check duplicate exercise order
        // Exclude the assignment currently being updated
        var orderExists =
            await store.HasExerciseOrderAsync(dayId, request.ExerciseOrder, assignmentId, cancellationToken);

        if (orderExists)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Exercise order already exists for this workout day."
            });
        }

        // Update existing assignment
        assignment.ExerciseId = request.ExerciseId;
        assignment.ExerciseOrder = request.ExerciseOrder;
        assignment.Sets = request.Sets;
        assignment.Reps = request.Reps;
        assignment.RestSeconds = request.RestSeconds;
        assignment.DurationSeconds = request.DurationSeconds;
        assignment.Notes = request.Notes?.Trim() ?? string.Empty;

        // Update parent workout plan timestamp
        plan.UpdatedAtUtc = DateTime.UtcNow;

        // Save changes
        await store.SaveChangesAsync(cancellationToken);

        // Return updated assignment
        return AdminTrainingResult.Ok(new WorkoutPlanExerciseResponse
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
    }

    public async Task<AdminTrainingResult> DeleteWorkoutPlanExerciseAsync(
        Guid planId,
        Guid dayId,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        // Verify workout plan exists
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound();
        }

        // Prevent deleting exercises from historical workout plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }
        // Verify workout plan is editable
        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(
                "Workout plan cannot be modified in its current review status.");
        }

        // Verify workout day belongs to the plan
        var day = await store.FindDayAsync(dayId, cancellationToken);

        if (day is null || day.WorkoutPlanId != planId)
        {
            return AdminTrainingResult.NotFound();
        }

        // Verify assignment belongs to the workout day
        var assignment = await store.FindExerciseAsync(assignmentId, cancellationToken);

        if (assignment is null || assignment.WorkoutPlanDayId != dayId)
        {
            return AdminTrainingResult.NotFound();
        }

        // Delete only the workout exercise assignment
        store.RemoveExercise(assignment);

        // Update parent workout plan timestamp
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        // Return success without response body
        return AdminTrainingResult.NoContent();
    }

    public async Task<AdminTrainingResult> ReorderWorkoutPlanExercisesAsync(
        Guid planId,
        Guid dayId,
        ReorderWorkoutPlanExercisesRequest request,
        CancellationToken cancellationToken)
    {
        // Verify workout plan exists
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        // Prevent reordering exercises in historical workout plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }
        // Verify workout plan is editable
        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active Draft or Rejected workout plans can be edited."
            });
        }

        // Verify workout day belongs to the plan
        var day = await store.FindDayAsync(dayId, cancellationToken);

        if (day is null || day.WorkoutPlanId != planId)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout day not found in this plan."
            });
        }

        // Prevent exercise reordering on rest days
        if (day.IsRestDay)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Cannot reorder exercises on a rest day."
            });
        }

        // Validate request
        if (request?.Exercises is null || request.Exercises.Count == 0)
        {
            return AdminTrainingResult.BadRequest(new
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
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Invalid exercise reorder values."
            });
        }

        // Prevent duplicate assignment IDs
        if (requestedItems
            .Select(x => x.AssignmentId)
            .Distinct()
            .Count() != requestedItems.Count)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Duplicate exercise assignment IDs are not allowed."
            });
        }

        // Validate consecutive positions starting from 1
        var requestedOrders = requestedItems
            .Select(x => x.ExerciseOrder)
            .OrderBy(x => x)
            .ToArray();

        var expectedOrders = Enumerable
            .Range(1, requestedItems.Count)
            .ToArray();

        if (!requestedOrders.SequenceEqual(expectedOrders))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Exercise positions must be unique and consecutive starting from 1."
            });
        }

        // Retrieve all assignments belonging to this workout day
        var assignments = await store.LoadDayExercisesAsync(dayId, cancellationToken);

        // Require the complete assignment list
        var existingIds = assignments
            .Select(x => x.Id)
            .ToHashSet();

        var requestedIds = requestedItems
            .Select(x => x.AssignmentId)
            .ToHashSet();

        if (!existingIds.SetEquals(requestedIds))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Reorder request must contain every exercise assignment belonging to this workout day."
            });
        }

        // Start transaction
        // Transaction managed by SerializableTransactionFilter.

        // Move assignments to temporary unused positions
        // Negative positions avoid collisions with existing positive positions.

        for (var i = 0; i < assignments.Count; i++)
        {
            assignments[i].ExerciseOrder = -(i + 1);
        }

        await store.SaveChangesAsync(cancellationToken);

        // Apply requested exercise positions
        var requestedOrderById = requestedItems.ToDictionary(
            x => x.AssignmentId,
            x => x.ExerciseOrder);

        foreach (var assignment in assignments)
        {
            assignment.ExerciseOrder = requestedOrderById[assignment.Id];
        }

        // Update parent plan timestamp
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        // Commit transaction
        // Transaction committed by SerializableTransactionFilter.

        // Return reordered assignments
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

        return AdminTrainingResult.Ok(response);
    }

    public async Task<AdminTrainingResult> ReorderWorkoutPlanDaysAsync(
        Guid planId,
        ReorderWorkoutPlanDaysRequest request,
        CancellationToken cancellationToken)
    {
        // Verify workout plan exists
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        // Prevent reordering workout days in historical plan versions.
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }
        // Verify workout plan is editable
        if (await store.HasAssignmentsAsync(planId, cancellationToken)) { return AdminTrainingResult.Conflict(new { Error = "This workout plan has been assigned to members and cannot be modified. Create a new workout plan version to make changes." }); }

        if (!WorkoutPlanReviewWorkflowValidator.CanEdit(
            plan.ReviewStatus,
            plan.IsActive))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only active Draft or Rejected workout plans can be edited."
            });
        }

        // Validate request
        if (request?.Days is null || request.Days.Count == 0)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "At least one workout day is required."
            });
        }

        var requestedDays = request.Days;

        // Validate day IDs and day numbers
        if (requestedDays.Any(x =>
            x is null ||
            x.DayId == Guid.Empty ||
            x.DayNumber < 1))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Invalid workout day reorder values."
            });
        }

        // Reject duplicate workout day IDs
        if (requestedDays
            .Select(x => x.DayId)
            .Distinct()
            .Count() != requestedDays.Count)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Duplicate workout day IDs are not allowed."
            });
        }

        // Verify day numbers are consecutive
        var requestedNumbers = requestedDays
            .Select(x => x.DayNumber)
            .OrderBy(x => x)
            .ToArray();

        var expectedNumbers = Enumerable
            .Range(1, requestedDays.Count)
            .ToArray();

        if (!requestedNumbers.SequenceEqual(expectedNumbers))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Workout day numbers must be unique and consecutive starting from 1."
            });
        }

        // Retrieve existing workout days
        var days = await store.LoadPlanDaysAsync(planId, cancellationToken);

        // Ensure all workout days belong to this plan
        var existingIds = days
            .Select(x => x.Id)
            .ToHashSet();

        var requestedIds = requestedDays
            .Select(x => x.DayId)
            .ToHashSet();

        if (!existingIds.SetEquals(requestedIds))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Reorder request must contain every workout day belonging to this workout plan."
            });
        }

        // Begin transaction
        // Transaction managed by SerializableTransactionFilter.

        // Assign temporary negative positions
        // This prevents collisions with the unique index
        // (WorkoutPlanId, DayNumber).
        for (var i = 0; i < days.Count; i++)
        {
            days[i].DayNumber = -(i + 1);
        }

        await store.SaveChangesAsync(cancellationToken);

        // Apply requested day numbers
        var requestedNumberById = requestedDays
            .ToDictionary(x => x.DayId, x => x.DayNumber);

        foreach (var day in days)
        {
            day.DayNumber = requestedNumberById[day.Id];
        }

        // Update workout plan timestamp
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        // Commit transaction
        // Transaction committed by SerializableTransactionFilter.

        // Return updated workout days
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

        return AdminTrainingResult.Ok(response);
    }
}
