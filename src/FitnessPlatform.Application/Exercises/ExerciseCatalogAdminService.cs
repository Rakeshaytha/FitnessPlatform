using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.Exercises;

public sealed class ExerciseCatalogAdminService(IExerciseCatalogStore store)
{
    public Task<ExerciseFilterOptions> FilterOptionsAsync(CancellationToken cancellationToken) =>
        ExerciseFilterOptionsQuery.LoadAsync(store, store.ReadExercises, cancellationToken);

    public async Task<ExerciseCatalogResult> GetAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var exercise = await store.FirstAsync(store.ReadExercises
            .Where(x => x.Id == id)
            .Select(x => new ExerciseResponse
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                Description = x.Description,
                MuscleGroup = x.MuscleGroup,
                ExerciseType = x.ExerciseType,
                TrackingMode = x.TrackingMode,
                ExerciseSubcategory = x.ExerciseSubcategory,
                PrimaryMuscles = x.PrimaryMuscles,
                SecondaryMuscles = x.SecondaryMuscles,
                MovementPattern = x.MovementPattern,
                DefaultSets = x.DefaultSets,
                DefaultReps = x.DefaultReps,
                DefaultDurationMinutes = x.DefaultDurationMinutes,
                DefaultRestSeconds = x.DefaultRestSeconds,
                MetValue = x.MetValue,
                Equipment = x.Equipment,
                DifficultyLevel = x.DifficultyLevel,
                TrainingLocation = x.TrainingLocation,
                Instructions = x.Instructions,
                VideoUrl = x.VideoUrl,
                ImageUrl = x.ImageUrl,
                GifUrl = x.GifUrl,
                EndImageUrl = x.EndImageUrl,
                IsActive = x.IsActive,
                ReviewStatus = x.ReviewStatus
            }), cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        return ExerciseCatalogResult.Ok(exercise);
    }

    public async Task<ExerciseCatalogResult> CreateAsync(
        SaveExerciseRequest request,
        CancellationToken cancellationToken)
    {
        var validationError = ExerciseValidator.Validate(request);

        if (validationError is not null)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = validationError
            });
        }

        var exerciseId = Guid.NewGuid();
        var exercise = new Exercise
        {
            Id = exerciseId,
            Code = $"EX-{exerciseId:N}".ToUpperInvariant(),
            Name = request.Name.Trim(),
            Description = request.Description.Trim(),
            MuscleGroup = request.MuscleGroup.Trim(),
            ExerciseType = string.IsNullOrWhiteSpace(request.ExerciseType) ? null : request.ExerciseType.Trim(),
            Equipment = request.Equipment.Trim(),
            DifficultyLevel = request.DifficultyLevel.Trim(),
            TrainingLocation = request.TrainingLocation.Trim(),
            Instructions = request.Instructions.Trim(),
            VideoUrl = request.VideoUrl,
            ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim(),
            GifUrl = request.GifUrl,
            EndImageUrl = request.EndImageUrl,
            PrimaryMuscles = request.PrimaryMuscles?.Trim(),
            SecondaryMuscles = request.SecondaryMuscles?.Trim(),
            IsActive = true,
            ReviewStatus = "Draft",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        store.AddExercise(exercise);

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Created(
            new ExerciseResponse
            {
                Id = exercise.Id,
                Code = exercise.Code,
                Name = exercise.Name,
                Description = exercise.Description,
                MuscleGroup = exercise.MuscleGroup,
                ExerciseType = exercise.ExerciseType,
            TrackingMode = exercise.TrackingMode,
                ExerciseSubcategory = exercise.ExerciseSubcategory,
                PrimaryMuscles = exercise.PrimaryMuscles,
                SecondaryMuscles = exercise.SecondaryMuscles,
                MovementPattern = exercise.MovementPattern,
                DefaultSets = exercise.DefaultSets,
                DefaultReps = exercise.DefaultReps,
                DefaultDurationMinutes = exercise.DefaultDurationMinutes,
                DefaultRestSeconds = exercise.DefaultRestSeconds,
                MetValue = exercise.MetValue,
                Equipment = exercise.Equipment,
                DifficultyLevel = exercise.DifficultyLevel,
                TrainingLocation = exercise.TrainingLocation,
                Instructions = exercise.Instructions,
                VideoUrl = exercise.VideoUrl,
                ImageUrl = exercise.ImageUrl,
                GifUrl = exercise.GifUrl,
                EndImageUrl = exercise.EndImageUrl,
                IsActive = exercise.IsActive,
                ReviewStatus = exercise.ReviewStatus
            });
    }

    public async Task<ExerciseCatalogResult> SetTrackingModeAsync(Guid id, string? mode, CancellationToken cancellationToken)
    {
        if (mode is not null && !ExerciseLoggingDefaults.TrackingModes.ContainsKey(mode))
            return ExerciseCatalogResult.BadRequest(new { Error = "Choose a valid exercise tracking mode." });

        var exercise = await store.FindForUpdateAsync(id, cancellationToken);
        if (exercise is null || exercise.OwnerUserId.HasValue)
            return ExerciseCatalogResult.NotFound(new { Error = "Exercise not found." });

        exercise.TrackingMode = mode;
        exercise.UpdatedAtUtc = DateTime.UtcNow;
        await store.SaveChangesAsync(cancellationToken);
        return ExerciseCatalogResult.NoContent();
    }

    public async Task<ExerciseCatalogResult> UpdateAsync(
        Guid id,
        SaveExerciseRequest request,
        CancellationToken cancellationToken)
    {
        var exercise = await store.FindForUpdateAsync(id, cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        if (exercise.ReviewStatus != "Draft")
        {
            return ExerciseCatalogResult.Conflict(new
            {
                Error = "Only Draft exercises can be updated."
            });
        }

        var validationError = ExerciseValidator.Validate(request);

        if (validationError is not null)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = validationError
            });
        }

        exercise.Name = request.Name.Trim();
        exercise.Description = request.Description.Trim();
        exercise.MuscleGroup = request.MuscleGroup.Trim();
        if (request.ExerciseType is not null)
            exercise.ExerciseType = string.IsNullOrWhiteSpace(request.ExerciseType) ? null : request.ExerciseType.Trim();
        exercise.Equipment = request.Equipment.Trim();
        exercise.DifficultyLevel = request.DifficultyLevel.Trim();
        exercise.TrainingLocation = request.TrainingLocation.Trim();
        exercise.Instructions = request.Instructions.Trim();
        exercise.VideoUrl = request.VideoUrl;
        exercise.GifUrl = request.GifUrl;
        if (request.EndImageUrl is not null) exercise.EndImageUrl = request.EndImageUrl;
        if (request.PrimaryMuscles is not null) exercise.PrimaryMuscles = request.PrimaryMuscles.Trim();
        if (request.SecondaryMuscles is not null) exercise.SecondaryMuscles = request.SecondaryMuscles.Trim();
        if (request.ImageUrl is not null)
        {
            exercise.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
        }

        // Preserve ID, CreatedAtUtc, IsActive and ReviewStatus
        exercise.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new ExerciseResponse
        {
            Id = exercise.Id,
            Code = exercise.Code,
            Name = exercise.Name,
            Description = exercise.Description,
            MuscleGroup = exercise.MuscleGroup,
            ExerciseType = exercise.ExerciseType,
            TrackingMode = exercise.TrackingMode,
            ExerciseSubcategory = exercise.ExerciseSubcategory,
            PrimaryMuscles = exercise.PrimaryMuscles,
            SecondaryMuscles = exercise.SecondaryMuscles,
            MovementPattern = exercise.MovementPattern,
            DefaultSets = exercise.DefaultSets,
            DefaultReps = exercise.DefaultReps,
            DefaultDurationMinutes = exercise.DefaultDurationMinutes,
            DefaultRestSeconds = exercise.DefaultRestSeconds,
            MetValue = exercise.MetValue,
            Equipment = exercise.Equipment,
            DifficultyLevel = exercise.DifficultyLevel,
            TrainingLocation = exercise.TrainingLocation,
            Instructions = exercise.Instructions,
            VideoUrl = exercise.VideoUrl,
            ImageUrl = exercise.ImageUrl,
            GifUrl = exercise.GifUrl,
            EndImageUrl = exercise.EndImageUrl,
            IsActive = exercise.IsActive,
            ReviewStatus = exercise.ReviewStatus
        });
    }

    public async Task<ExerciseCatalogResult> SearchAsync(
        string? muscleGroup,
        string? exerciseType,
        bool? uncategorizedOnly,
        string? equipment,
        string? difficultyLevel,
        string? trainingLocation,
        string? search,
        string? reviewStatus,
        bool? activeOnly,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken, bool summaryOnly = false)
    {
        int currentPage = page ?? 1;
        int currentPageSize = pageSize ?? 20;

        if (currentPage < 1)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = "Page must be greater than zero."
            });
        }

        if (currentPageSize < 1 || currentPageSize > 100)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = "PageSize must be between 1 and 100."
            });
        }

        var query = store.ReadExercises
            .AsQueryable();

        if (uncategorizedOnly == true)
        {
            query = query.Where(exercise => exercise.ExerciseType == null || exercise.ExerciseType == "");
        }

        if (!string.IsNullOrWhiteSpace(exerciseType))
        {
            var type = exerciseType.Trim();
            query = query.Where(exercise => exercise.ExerciseType == type);
        }

        if (!string.IsNullOrWhiteSpace(muscleGroup))
        {
            string value = muscleGroup.Trim();

            query = query.Where(x => x.MuscleGroup == value);
        }

        if (!string.IsNullOrWhiteSpace(equipment))
        {
            string value = equipment.Trim();

            query = query.Where(x => x.Equipment == value);
        }

        if (!string.IsNullOrWhiteSpace(difficultyLevel))
        {
            string value = difficultyLevel.Trim();

            query = query.Where(x => x.DifficultyLevel == value);
        }

        if (!string.IsNullOrWhiteSpace(trainingLocation))
        {
            string value = trainingLocation.Trim();

            query = query.Where(x =>
                x.TrainingLocation == value ||
                x.TrainingLocation == "Both");
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string value = search.Trim();

            query = query.Where(x =>
                x.Name.Contains(value) ||
                x.Code.Contains(value));
        }

        if (activeOnly == true)
        {
            query = query.Where(x => x.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(reviewStatus))
        {
            string value = reviewStatus.Trim();

            query = query.Where(x => x.ReviewStatus == value);
        }

        int totalCount = await store.CountAsync(query, cancellationToken);

        var pageQuery = query
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Skip((currentPage - 1) * currentPageSize)
            .Take(currentPageSize);
        // The Back Office opens a separate detail request for media, instructions and muscle tags.
        var exercises = summaryOnly
            ? await store.ListAsync(pageQuery.Select(x => new ExerciseResponse
            {
                Id = x.Id, Code = x.Code, Name = x.Name, Equipment = x.Equipment,
                IsActive = x.IsActive, ReviewStatus = x.ReviewStatus
            }), cancellationToken)
            : await store.ListAsync(pageQuery
            .Select(x => new ExerciseResponse
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                Description = x.Description,
                MuscleGroup = x.MuscleGroup,
                ExerciseType = x.ExerciseType,
                TrackingMode = x.TrackingMode,
                ExerciseSubcategory = x.ExerciseSubcategory,
                PrimaryMuscles = x.PrimaryMuscles,
                SecondaryMuscles = x.SecondaryMuscles,
                MovementPattern = x.MovementPattern,
                DefaultSets = x.DefaultSets,
                DefaultReps = x.DefaultReps,
                DefaultDurationMinutes = x.DefaultDurationMinutes,
                DefaultRestSeconds = x.DefaultRestSeconds,
                MetValue = x.MetValue,
                Equipment = x.Equipment,
                DifficultyLevel = x.DifficultyLevel,
                TrainingLocation = x.TrainingLocation,
                Instructions = x.Instructions,
                VideoUrl = x.VideoUrl,
                ImageUrl = x.ImageUrl,
                GifUrl = x.GifUrl,
                EndImageUrl = x.EndImageUrl,
                IsActive = x.IsActive,
                ReviewStatus = x.ReviewStatus
            }), cancellationToken);

        var response = new PagedExerciseResponse
        {
            Page = currentPage,
            PageSize = currentPageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(
                totalCount / (double)currentPageSize),
            Items = exercises
        };

        return ExerciseCatalogResult.Ok(response);
    }

    public async Task<ExerciseCatalogResult> SubmitForReviewAsync(
        Guid id,
        string? reviewerId,
        CancellationToken cancellationToken)
    {
        var exercise = await store.FindForUpdateAsync(id, cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        if (!ExerciseReviewWorkflowValidator.CanSubmitForReview(exercise.ReviewStatus))
        {
            return ExerciseCatalogResult.Conflict(new
            {
                Error = "Only Draft exercises can be submitted for review."
            });
        }

        var previousStatus = exercise.ReviewStatus;
        var updatedAtUtc = DateTime.UtcNow;

        exercise.ReviewStatus = "In Review";
        exercise.UpdatedAtUtc = updatedAtUtc;

        store.AddAudit(new ExerciseReviewAudit
        {
            ExerciseId = exercise.Id,
            PreviousStatus = previousStatus,
            NewStatus = "In Review",
            Action = "Submit",
            ActionSource = "Individual",
            PerformedByUserId = reviewerId,
            PerformedAtUtc = updatedAtUtc
        });

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            exercise.Id,
            exercise.Code,
            exercise.Name,
            exercise.ReviewStatus,
            exercise.UpdatedAtUtc
        });
    }

    public async Task<ExerciseCatalogResult> ApproveAsync(
        Guid id,
        ReviewCommentRequest? request,
        string? reviewerId,
        CancellationToken cancellationToken,
        bool requireIndependentReviewer = false)
    {
        var exercise = await store.FindForUpdateAsync(id, cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        if (!ExerciseReviewWorkflowValidator.CanApprove(exercise.ReviewStatus, exercise.IsActive))
        {
            if (exercise.ReviewStatus != "In Review")
            {
                return ExerciseCatalogResult.Conflict(new
                {
                    Error = "Only exercises in review can be approved."
                });
            }

            return ExerciseCatalogResult.Conflict(new
            {
                Error = "Inactive exercises cannot be approved."
            });
        }

        if (requireIndependentReviewer)
        {
            var lastSubmitter = await store.FirstAsync(
                store.ReviewAudits
                    .Where(a => a.ExerciseId == exercise.Id && a.Action == "Submit")
                    .OrderByDescending(a => a.PerformedAtUtc)
                    .Select(a => a.PerformedByUserId),
                cancellationToken);
            if (!ExerciseReviewWorkflowValidator.IsIndependentReviewer(lastSubmitter, reviewerId))
            {
                return ExerciseCatalogResult.Conflict(new
                {
                    Error = "An independent reviewer must approve this exercise. The submitter cannot approve their own submission."
                });
            }
        }

        var comment = request?.Comment?.Trim();
        if (comment?.Length > 1000)
        {
            return ExerciseCatalogResult.BadRequest(new { Error = "Review comments cannot exceed 1000 characters." });
        }

        var previousStatus = exercise.ReviewStatus;
        var updatedAtUtc = DateTime.UtcNow;

        exercise.ReviewStatus = "Approved";
        exercise.UpdatedAtUtc = updatedAtUtc;

        store.AddAudit(new ExerciseReviewAudit
        {
            ExerciseId = exercise.Id,
            PreviousStatus = previousStatus,
            NewStatus = "Approved",
            Action = "Approve",
            Comment = comment,
            ActionSource = "Individual",
            PerformedByUserId = reviewerId,
            PerformedAtUtc = updatedAtUtc
        });
        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            exercise.Id,
            exercise.Code,
            exercise.Name,
            exercise.ReviewStatus,
            exercise.IsActive,
            exercise.UpdatedAtUtc
        });
    }

    public async Task<ExerciseCatalogResult> DecideReviewAsync(
        Guid id,
        string decision,
        ReviewCommentRequest? request,
        string? reviewerId,
        CancellationToken cancellationToken)
    {
        var exercise = await store.FindForUpdateAsync(id, cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        if (!ExerciseReviewWorkflowValidator.CanApprove(exercise.ReviewStatus, exercise.IsActive))
        {
            if (exercise.ReviewStatus != "In Review")
            {
                return ExerciseCatalogResult.Conflict(new
                {
                    Error = "Only exercises in review can be reviewed."
                });
            }

            return ExerciseCatalogResult.Conflict(new
            {
                Error = "Inactive exercises cannot be reviewed."
            });
        }

        var comment = request?.Comment?.Trim();
        if (string.IsNullOrWhiteSpace(comment))
        {
            return ExerciseCatalogResult.BadRequest(new { Error = "A review comment is required." });
        }

        if (comment.Length > 1000)
        {
            return ExerciseCatalogResult.BadRequest(new { Error = "Review comments cannot exceed 1000 characters." });
        }

        var previousStatus = exercise.ReviewStatus;
        var updatedAtUtc = DateTime.UtcNow;

        var correcting = decision == "request-correction";
        exercise.ReviewStatus = correcting ? "Draft" : "Rejected";
        exercise.UpdatedAtUtc = updatedAtUtc;

        store.AddAudit(new ExerciseReviewAudit
        {
            ExerciseId = exercise.Id,
            PreviousStatus = previousStatus,
            NewStatus = exercise.ReviewStatus,
            Action = correcting ? "Request correction" : "Reject",
            Comment = comment,
            ActionSource = "Individual",
            PerformedByUserId = reviewerId,
            PerformedAtUtc = updatedAtUtc
        });
        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            exercise.Id,
            exercise.Code,
            exercise.Name,
            exercise.ReviewStatus,
            exercise.IsActive,
            exercise.UpdatedAtUtc
        });
    }

    public async Task<ExerciseCatalogResult> RetireAsync(
        Guid id,
        string? reviewerId,
        CancellationToken cancellationToken)
    {
        var exercise = await store.FindForUpdateAsync(id, cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        if (!ExerciseReviewWorkflowValidator.CanRetire(exercise.ReviewStatus))
        {
            return ExerciseCatalogResult.Conflict(new
            {
                Error = "Only Approved exercises can be retired."
            });
        }

        var previousStatus = exercise.ReviewStatus;
        var updatedAtUtc = DateTime.UtcNow;

        exercise.ReviewStatus = "Retired";
        exercise.IsActive = false;
        exercise.UpdatedAtUtc = updatedAtUtc;

        store.AddAudit(new ExerciseReviewAudit
        {
            ExerciseId = exercise.Id,
            PreviousStatus = previousStatus,
            NewStatus = "Retired",
            Action = "Retire",
            ActionSource = "Individual",
            PerformedByUserId = reviewerId,
            PerformedAtUtc = updatedAtUtc
        });

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            exercise.Id,
            exercise.Code,
            exercise.Name,
            exercise.ReviewStatus,
            exercise.IsActive,
            exercise.UpdatedAtUtc
        });
    }

    public async Task<ExerciseCatalogResult> BulkSubmitAsync(
        BulkExerciseReviewRequest request,
        string? reviewerId,
        CancellationToken cancellationToken)
    {
        if (request.ExerciseIds is null || request.ExerciseIds.Count == 0)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = "At least one exercise ID is required."
            });
        }

        var ids = request.ExerciseIds.Distinct().ToList();

        var exercises = await store.FindForUpdateAsync(ids, cancellationToken);

        if (exercises.Count != ids.Count)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = "One or more exercise IDs were not found."
            });
        }

        if (exercises.Any(x => !ExerciseReviewWorkflowValidator.CanBulkSubmitForReview(x.ReviewStatus, x.IsActive)))
        {
            return ExerciseCatalogResult.Conflict(new
            {
                Error = "All exercises must be active and in Draft status."
            });
        }

        var updatedAtUtc = DateTime.UtcNow;

        foreach (var exercise in exercises)
        {
            var previousStatus = exercise.ReviewStatus;

            exercise.ReviewStatus = "In Review";
            exercise.UpdatedAtUtc = updatedAtUtc;

            store.AddAudit(new ExerciseReviewAudit
            {
                ExerciseId = exercise.Id,
                PreviousStatus = previousStatus,
                NewStatus = "In Review",
                Action = "Submit",
                ActionSource = "Bulk",
                PerformedByUserId = reviewerId,
                PerformedAtUtc = updatedAtUtc
            });
        }

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            UpdatedCount = exercises.Count,
            ReviewStatus = "In Review"
        });
    }

    public async Task<ExerciseCatalogResult> BulkApproveAsync(
        BulkExerciseReviewRequest request,
        string? reviewerId,
        CancellationToken cancellationToken,
        bool requireIndependentReviewer = false)
    {
        if (request.ExerciseIds is null || request.ExerciseIds.Count == 0)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = "At least one exercise ID is required."
            });
        }

        var ids = request.ExerciseIds.Distinct().ToList();

        var exercises = await store.FindForUpdateAsync(ids, cancellationToken);

        if (exercises.Count != ids.Count)
        {
            return ExerciseCatalogResult.BadRequest(new
            {
                Error = "One or more exercise IDs were not found."
            });
        }

        if (exercises.Any(x => !ExerciseReviewWorkflowValidator.CanBulkApprove(x.ReviewStatus, x.IsActive)))
        {
            return ExerciseCatalogResult.Conflict(new
            {
                Error = "All exercises must be active and in review before approval."
            });
        }

        if (requireIndependentReviewer)
        {
            var submitAudits = await store.ListAsync(
                store.ReviewAudits
                    .Where(a => ids.Contains(a.ExerciseId) && a.Action == "Submit")
                    .OrderByDescending(a => a.PerformedAtUtc)
                    .Select(a => new { a.ExerciseId, a.PerformedByUserId }),
                cancellationToken);
            var latestSubmitters = submitAudits
                .GroupBy(a => a.ExerciseId)
                .ToDictionary(g => g.Key, g => g.First().PerformedByUserId);

            if (ids.Any(id => !ExerciseReviewWorkflowValidator.IsIndependentReviewer(
                latestSubmitters.GetValueOrDefault(id), reviewerId)))
            {
                return ExerciseCatalogResult.Conflict(new
                {
                    Error = "An independent reviewer must approve every exercise in the batch. A submitter cannot approve their own submission."
                });
            }
        }

        var comment = request.Comment?.Trim();
        if (comment?.Length > 1000)
        {
            return ExerciseCatalogResult.BadRequest(new { Error = "Review comments cannot exceed 1000 characters." });
        }

        var updatedAtUtc = DateTime.UtcNow;

        foreach (var exercise in exercises)
        {
            var previousStatus = exercise.ReviewStatus;

            exercise.ReviewStatus = "Approved";
            exercise.UpdatedAtUtc = updatedAtUtc;

            store.AddAudit(new ExerciseReviewAudit
            {
                ExerciseId = exercise.Id,
                PreviousStatus = previousStatus,
                NewStatus = "Approved",
                Action = "Approve",
                ActionSource = "Bulk",
                Comment = comment,
                PerformedByUserId = reviewerId,
                PerformedAtUtc = updatedAtUtc
            });
        }

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            UpdatedCount = exercises.Count,
            ReviewStatus = "Approved"
        });
    }

    public async Task<ExerciseCatalogResult> EmergencyDisableAsync(
        Guid id,
        EmergencyDisableRequest request,
        string? reviewerId,
        CancellationToken cancellationToken)
    {
        var validationError = ExerciseReviewWorkflowValidator.ValidateEmergencyDisable(
            request?.IncidentReference,
            request?.Reason);
        if (validationError is not null)
        {
            return ExerciseCatalogResult.BadRequest(new { Error = validationError });
        }

        var exercise = await store.FindForUpdateAsync(id, cancellationToken);
        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound(new { Error = "Exercise not found." });
        }

        if (!exercise.IsActive && exercise.ReviewStatus == "Disabled")
        {
            return ExerciseCatalogResult.Conflict(new { Error = "Exercise is already emergency-disabled." });
        }

        var previousStatus = exercise.ReviewStatus;
        var updatedAtUtc = DateTime.UtcNow;
        var incident = request!.IncidentReference.Trim();
        var reason = request.Reason.Trim();

        exercise.IsActive = false;
        exercise.ReviewStatus = "Disabled";
        exercise.UpdatedAtUtc = updatedAtUtc;

        store.AddAudit(new ExerciseReviewAudit
        {
            ExerciseId = exercise.Id,
            PreviousStatus = previousStatus,
            NewStatus = "Disabled",
            Action = "EmergencyDisable",
            ActionSource = "Incident",
            Comment = $"[{incident}] {reason}",
            PerformedByUserId = reviewerId,
            PerformedAtUtc = updatedAtUtc
        });

        await store.SaveChangesAsync(cancellationToken);

        return ExerciseCatalogResult.Ok(new
        {
            exercise.Id,
            exercise.Code,
            exercise.Name,
            exercise.ReviewStatus,
            exercise.IsActive,
            IncidentReference = incident,
            exercise.UpdatedAtUtc
        });
    }

    public async Task<ExerciseCatalogResult> ReadAuditHistoryAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var exerciseExists = await store.AnyAsync(store.ReadExercises, x => x.Id == id, cancellationToken);

        if (!exerciseExists)
        {
            return ExerciseCatalogResult.NotFound(new
            {
                Error = "Exercise not found."
            });
        }

        var history = await store.ListAsync(store.ReviewAudits
            .Where(x => x.ExerciseId == id)
            .OrderByDescending(x => x.PerformedAtUtc)
            .ThenByDescending(x => x.Id)
            .Select(x => new ExerciseReviewAuditResponse
            {
                Id = x.Id,
                ExerciseId = x.ExerciseId,
                PreviousStatus = x.PreviousStatus,
                NewStatus = x.NewStatus,
                Action = x.Action,
                ActionSource = x.ActionSource,
                PerformedByUserId = x.PerformedByUserId,
                Comment = x.Comment,
                PerformedAtUtc = x.PerformedAtUtc
            }), cancellationToken);

        var actorIds = history.Select(entry => Guid.TryParse(entry.PerformedByUserId, out var actorId)
                ? actorId : Guid.Empty)
            .Where(actorId => actorId != Guid.Empty)
            .Distinct()
            .ToArray();

        if (actorIds.Length > 0)
        {
            var actors = await store.GetReviewerEmailsAsync(actorIds, cancellationToken);

            foreach (var entry in history)
            {
                if (Guid.TryParse(entry.PerformedByUserId, out var actorId))
                {
                    entry.PerformedByEmail = actors.GetValueOrDefault(actorId);
                }
            }
        }

        return ExerciseCatalogResult.Ok(new
        {
            ExerciseId = id,
            TotalRecords = history.Count,
            History = history
        });
    }
}
