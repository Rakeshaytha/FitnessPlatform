using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public sealed class AdminTrainingService(IAdminTrainingStore store, IAppPreferenceStore preferences)
{
    private const string AuditPreferenceKey = "workout-plan-audit";
    public async Task<AdminTrainingResult> DeactivateAsync(
        Guid planId,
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

        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (!plan.IsActive)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Workout plan is already inactive."
            });
        }

        plan.IsActive = false;
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.IsActive,
            plan.UpdatedAtUtc
        });
    }

    public async Task<AdminTrainingResult> ActivateAsync(
        Guid planId,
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

        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (plan.IsActive)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Workout plan is already active."
            });
        }

        if (!await store.HasPlanDaysAsync(planId, cancellationToken))
        {
            return AdminTrainingResult.Conflict(new { Error = "Add at least one workout day before activating the plan." });
        }

        plan.IsActive = true;

        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.IsActive,
            plan.UpdatedAtUtc
        });
    }

    public async Task<AdminTrainingResult> SubmitForReviewAsync(
        Guid planId,
        CancellationToken cancellationToken,
        string? submittedByUserId = null)
    {
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }
        if (plan.ReviewStatus != "Draft" &&
            plan.ReviewStatus != "Rejected")
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only Draft or Rejected workout plans can be submitted for review."
            });
        }

        if (!WorkoutPlanReviewWorkflowValidator.CanSubmitForReview(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Inactive workout plans cannot be submitted for review."
            });
        }

        var days = await store.ListPlanDaysAsync(planId, cancellationToken);

        if (days.Count == 0)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Workout plan must contain at least one workout day."
            });
        }

        var workoutDayIds = days
            .Where(d => !d.IsRestDay)
            .Select(d => d.Id)
            .ToList();

        if (workoutDayIds.Count == 0)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Workout plan must contain at least one training day."
            });
        }

        var daysWithExercises = await store.ListDaysWithExercisesAsync(workoutDayIds, cancellationToken);

        if (workoutDayIds.Except(daysWithExercises).Any())
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Every non-rest workout day must contain at least one exercise."
            });
        }

        var previousStatus = plan.ReviewStatus;
        plan.ReviewStatus = "In Review";

        plan.RejectionReason = null;

        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);
        await AppendAuditAsync(plan.Id, new ContentGovernanceAuditEntry(
            Guid.NewGuid(), "Submit", previousStatus, "In Review", submittedByUserId, DateTimeOffset.UtcNow), cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.Name,
            plan.ReviewStatus,
            plan.IsActive,
            plan.UpdatedAtUtc,
            Message = "Workout plan submitted for review successfully."
        });
    }

    public async Task<AdminTrainingResult> ApproveAsync(
        Guid planId,
        ReviewCommentRequest? request,
        CancellationToken cancellationToken,
        string? reviewerUserId = null,
        bool requireIndependentReviewer = false)
    {
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (plan.ReviewStatus != "In Review")
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only workout plans under review can be approved."
            });
        }

        if (!WorkoutPlanReviewWorkflowValidator.CanApprove(
                plan.ReviewStatus,
                plan.IsActive))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Inactive workout plans cannot be approved."
            });
        }

        if (requireIndependentReviewer)
        {
            var audits = await ReadAuditsAsync(plan.Id, cancellationToken);
            var lastSubmitter = audits
                .Where(a => a.Action == "Submit")
                .OrderByDescending(a => a.PerformedAtUtc)
                .Select(a => a.PerformedByUserId)
                .FirstOrDefault();

            if (!WorkoutPlanReviewWorkflowValidator.IsIndependentReviewer(lastSubmitter, reviewerUserId))
            {
                return AdminTrainingResult.Conflict(new
                {
                    Error = "An independent reviewer must approve this workout plan. The submitter cannot approve their own submission."
                });
            }
        }

        var comment = request?.Comment?.Trim();
        if (comment?.Length > 1000)
        {
            return AdminTrainingResult.BadRequest(new { Error = "Review comments cannot exceed 1000 characters." });
        }

        var previousStatus = plan.ReviewStatus;
        plan.ReviewComment = comment;
        plan.ReviewStatus = "Approved";
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);
        await AppendAuditAsync(plan.Id, new ContentGovernanceAuditEntry(
            Guid.NewGuid(), "Approve", previousStatus, "Approved", reviewerUserId, DateTimeOffset.UtcNow, Comment: comment), cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.Name,
            plan.ReviewStatus,
            plan.IsActive,
            plan.UpdatedAtUtc,
            Message = "Workout plan approved successfully."
        });
    }

    public async Task<AdminTrainingResult> EmergencyDisableAsync(
        Guid planId,
        EmergencyDisableRequest request,
        string? reviewerUserId,
        CancellationToken cancellationToken)
    {
        var validationError = WorkoutPlanReviewWorkflowValidator.ValidateEmergencyDisable(
            request?.IncidentReference,
            request?.Reason);
        if (validationError is not null)
        {
            return AdminTrainingResult.BadRequest(new { Error = validationError });
        }

        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);
        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new { Error = "Workout plan not found." });
        }

        if (!plan.IsActive && plan.ReviewStatus == "Disabled")
        {
            return AdminTrainingResult.Conflict(new { Error = "Workout plan is already emergency-disabled." });
        }

        var previousStatus = plan.ReviewStatus;
        var incident = request!.IncidentReference.Trim();
        var reason = request.Reason.Trim();

        plan.IsActive = false;
        plan.ReviewStatus = "Disabled";
        plan.ReviewComment = $"[{incident}] {reason}";
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);
        await AppendAuditAsync(plan.Id, new ContentGovernanceAuditEntry(
            Guid.NewGuid(), "EmergencyDisable", previousStatus, "Disabled", reviewerUserId, DateTimeOffset.UtcNow,
            IncidentReference: incident, Comment: reason), cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.Name,
            plan.VersionNumber,
            plan.ReviewStatus,
            plan.IsActive,
            IncidentReference = incident,
            plan.UpdatedAtUtc,
            Message = "Workout plan emergency-disabled."
        });
    }

    public async Task<AdminTrainingResult> GetAuditHistoryAsync(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var plan = await store.FindAdminPlanAsync(planId, cancellationToken);
        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new { Error = "Workout plan not found." });
        }

        var audits = await ReadAuditsAsync(planId, cancellationToken);
        return AdminTrainingResult.Ok(audits.OrderByDescending(a => a.PerformedAtUtc).ToArray());
    }

    private async Task<List<ContentGovernanceAuditEntry>> ReadAuditsAsync(Guid planId, CancellationToken cancellationToken) =>
        await preferences.ReadAsync<List<ContentGovernanceAuditEntry>>(AuditPreferenceKey, planId, cancellationToken) ?? [];

    private async Task AppendAuditAsync(Guid planId, ContentGovernanceAuditEntry entry, CancellationToken cancellationToken)
    {
        var audits = await ReadAuditsAsync(planId, cancellationToken);
        audits.Add(entry);
        await preferences.SaveAsync(AuditPreferenceKey, planId, audits, cancellationToken);
    }

    public async Task<AdminTrainingResult> RejectAsync(
        Guid planId,
        RejectWorkoutPlanRequest request,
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
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (!WorkoutPlanReviewWorkflowValidator.CanReject(
                plan.ReviewStatus))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only workout plans under review can be rejected."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A rejection reason is required."
            });
        }

        if (request.Reason.Trim().Length > 1000)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Rejection reason cannot exceed 1000 characters."
            });
        }

        plan.ReviewStatus = "Rejected";

        plan.RejectionReason = request.Reason.Trim();
        plan.ReviewComment = plan.RejectionReason;
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.Name,
            plan.ReviewStatus,
            plan.RejectionReason,
            plan.UpdatedAtUtc,
            Message = "Workout plan rejected successfully."
        });
    }

    public async Task<AdminTrainingResult> RequestCorrectionAsync(
        Guid planId,
        ReviewCommentRequest request,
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
        if (!plan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be modified."
            });
        }

        if (!WorkoutPlanReviewWorkflowValidator.CanReject(
                plan.ReviewStatus))
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only workout plans under review can be returned for correction."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Comment))
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A correction comment is required."
            });
        }

        if (request.Comment.Trim().Length > 1000)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Review comments cannot exceed 1000 characters."
            });
        }

        plan.ReviewStatus = "Draft";

        plan.RejectionReason = null;
        plan.ReviewComment = request.Comment.Trim();
        plan.UpdatedAtUtc = DateTime.UtcNow;

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.Ok(new
        {
            plan.Id,
            plan.Name,
            plan.ReviewStatus,
            plan.ReviewComment,
            plan.UpdatedAtUtc,
            Message = "Workout plan returned for correction."
        });
    }

    public async Task<AdminTrainingResult> AssignAsync(Guid? adminUserId, Guid profileId, AssignWorkoutPlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!adminUserId.HasValue)
        {
            return AdminTrainingResult.Unauthorized();
        }

        if (profileId == Guid.Empty)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A valid member profile ID is required."
            });
        }

        if (request.WorkoutPlanId == Guid.Empty)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A valid workout plan ID is required."
            });
        }

        if (request.StartDate == default)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A valid assignment start date is required."
            });
        }

        if (request.EndDate.HasValue &&
            request.EndDate.Value < request.StartDate)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "End date cannot be earlier than start date."
            });
        }

        var notes = string.IsNullOrWhiteSpace(request.Notes)
            ? null
            : request.Notes.Trim();

        if (notes != null && notes.Length > 1000)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Assignment notes cannot exceed 1000 characters."
            });
        }

        return await store.RunAssignmentTransactionAsync(
            ct => AssignCoreAsync(adminUserId.Value, profileId, request, notes, ct), cancellationToken);
    }

    private async Task<AdminTrainingResult> AssignCoreAsync(Guid adminUserId, Guid profileId,
        AssignWorkoutPlanRequest request, string? notes, CancellationToken cancellationToken)
    {
        var profileExists = await store.ProfileExistsAsync(profileId, cancellationToken);

        if (!profileExists)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var workoutPlan = await store.FindAdminPlanAsync(request.WorkoutPlanId, cancellationToken);

        if (workoutPlan is null || workoutPlan.OwnerProfileId is not null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        if (workoutPlan.ReviewStatus != "Approved")
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only approved workout plans can be assigned."
            });
        }

        if (!workoutPlan.IsActive)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Inactive workout plans cannot be assigned."
            });
        }

        if (!workoutPlan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Historical workout plan versions cannot be assigned."
            });
        }

        var existingAssignment =
            await store.FindActiveAssignmentAsync(profileId, cancellationToken);

        if (existingAssignment != null &&
            existingAssignment.WorkoutPlanId == workoutPlan.Id)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "This workout plan is already assigned to the member."
            });
        }

        var now = DateTime.UtcNow;

        if (existingAssignment != null)
        {
            existingAssignment.Status = "Inactive";

            existingAssignment.DeactivatedAtUtc = now;

            existingAssignment.UpdatedAtUtc = now;

            await store.SaveChangesAsync(cancellationToken);
        }

        var assignment = new MemberWorkoutPlanAssignment
        {
            Id = Guid.NewGuid(),

            UserProfileId = profileId,

            WorkoutPlanId = workoutPlan.Id,

            WorkoutPlan = workoutPlan,

            Status = "Active",

            StartDate = request.StartDate,

            EndDate = request.EndDate,

            AssignedAtUtc = now,

            AssignedByUserId = adminUserId,

            Notes = notes,

            DeactivatedAtUtc = null,

            CreatedAtUtc = now,

            UpdatedAtUtc = now
        };

        store.AddAssignment(assignment);

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.Created(MemberTrainingPlanMapper.MapAssignmentResponse(assignment));
    }

    public async Task<AdminTrainingResult> GetAssignmentHistoryAsync(Guid profileId, CancellationToken cancellationToken)
    {
        if (profileId == Guid.Empty)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A valid member profile ID is required."
            });
        }

        var profileExists = await store.ProfileExistsAsync(profileId, cancellationToken);

        if (!profileExists)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var assignments = await store.ReadAssignmentHistoryAsync(profileId, cancellationToken);

        var assignmentResponses = assignments
            .Select(MemberTrainingPlanMapper.MapAssignmentResponse)
            .ToList();

        var activeAssignment = assignmentResponses
            .SingleOrDefault(x => x.Status == "Active");

        var response = new MemberWorkoutPlanAssignmentHistoryResponse
        {
            UserProfileId = profileId,
            TotalAssignments = assignmentResponses.Count,
            ActiveAssignment = activeAssignment,
            Assignments = assignmentResponses
        };

        return AdminTrainingResult.Ok(response);
    }

    public async Task<AdminTrainingResult> GetActiveAssignmentAsync(Guid profileId, CancellationToken cancellationToken)
    {
        if (profileId == Guid.Empty)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "A valid member profile ID is required."
            });
        }

        var profileExists = await store.ProfileExistsAsync(profileId, cancellationToken);

        if (!profileExists)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Member profile not found."
            });
        }

        var assignment = await store.ReadActiveAssignmentAsync(profileId, cancellationToken);

        if (assignment == null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "No active workout plan assignment found for this member."
            });
        }

        return AdminTrainingResult.Ok(MemberTrainingPlanMapper.MapAssignmentResponse(assignment));
    }

    public async Task<AdminTrainingResult> DuplicateAsync(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var sourcePlan = await store.ReadAdminPlanAsync(planId, cancellationToken);

        if (sourcePlan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        var sourceDays = (await store.ListPlanDaysAsync(planId, cancellationToken))
            .OrderBy(d => d.DayNumber)
            .ToList();

        var sourceDayIds = sourceDays.Select(d => d.Id).ToList();

        var sourceExercises = (await store.ListPlanExercisesAsync(sourceDayIds, cancellationToken))
            .OrderBy(e => e.ExerciseOrder)
            .ToList();

        var now = DateTime.UtcNow;
        var duplicatePlanId = Guid.NewGuid();

        var duplicatePlan = new WorkoutPlan
        {
            Id = duplicatePlanId,
            CoverPhoto = sourcePlan.CoverPhoto,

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


        store.AddPlan(duplicatePlan, CopyDays(duplicatePlan.Id, sourceDays, sourceExercises));

        await store.SaveChangesAsync(cancellationToken);

        return AdminTrainingResult.CreatedPlan(duplicatePlan.Id,
            new WorkoutPlanResponse
            {
                Id = duplicatePlan.Id,
                CoverPhoto = duplicatePlan.CoverPhoto,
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
    }

    public async Task<AdminTrainingResult> CreateVersionAsync(
        Guid planId,
        CancellationToken cancellationToken)
    {

        var sourcePlan = await store.FindAdminPlanAsync(planId, cancellationToken);

        if (sourcePlan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        if (!sourcePlan.IsLatestVersion)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Only the latest workout plan version can be versioned."
            });
        }

        var latestVersionNumber = await store.GetLatestVersionNumberAsync(sourcePlan.VersionGroupId, cancellationToken);

        if (sourcePlan.VersionNumber != latestVersionNumber)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "The selected workout plan is not the latest version."
            });
        }

        if (latestVersionNumber == int.MaxValue)
        {
            return AdminTrainingResult.Conflict(new
            {
                Error = "Maximum workout plan version number reached."
            });
        }

        var sourceDays = (await store.ListPlanDaysAsync(sourcePlan.Id, cancellationToken))
            .OrderBy(d => d.DayNumber)
            .ToList();

        var sourceDayIds = sourceDays
            .Select(d => d.Id)
            .ToList();

        var sourceExercises = (await store.ListPlanExercisesAsync(sourceDayIds, cancellationToken))
            .OrderBy(e => e.ExerciseOrder)
            .ToList();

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

        store.AddPlan(newPlan, CopyDays(newPlan.Id, sourceDays, sourceExercises));

        await store.SaveChangesAsync(cancellationToken);


        return AdminTrainingResult.CreatedPlan(newPlan.Id,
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
    }

    public async Task<AdminTrainingResult> GetVersionHistoryAsync(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var plan = await store.ReadAdminPlanAsync(planId, cancellationToken);

        if (plan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        var versions = (await store.ReadVersionsAsync(plan.VersionGroupId, cancellationToken))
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
            .ToList();

        return AdminTrainingResult.Ok(new
        {
            PlanId = planId,
            VersionGroupId = plan.VersionGroupId,
            TotalVersions = versions.Count,
            Versions = versions
        });
    }

    public async Task<AdminTrainingResult> GetVersionAsync(
        Guid planId,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        if (versionNumber < 1)
        {
            return AdminTrainingResult.BadRequest(new
            {
                Error = "Version number must be greater than zero."
            });
        }

        var sourcePlan = await store.ReadAdminPlanAsync(planId, cancellationToken);

        if (sourcePlan is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = "Workout plan not found."
            });
        }

        var version = await store.ReadVersionAsync(sourcePlan.VersionGroupId, versionNumber, cancellationToken);

        if (version is null)
        {
            return AdminTrainingResult.NotFound(new
            {
                Error = $"Workout plan version {versionNumber} not found."
            });
        }

        var days = (await store.ListPlanDaysAsync(version.Id, cancellationToken))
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
            .ToList();

        var dayIds = days.Select(d => d.Id).ToList();

        var exercises = (await store.ListPlanExercisesAsync(dayIds, cancellationToken))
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
            .ToList();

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

        return AdminTrainingResult.Ok(new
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
    }

    private static List<WorkoutPlanDay> CopyDays(Guid planId, List<WorkoutPlanDay> sourceDays, List<WorkoutPlanExercise> sourceExercises)
    {
        var exercisesByDay = sourceExercises.ToLookup(exercise => exercise.WorkoutPlanDayId);
        return sourceDays.Select(source =>
        {
            var day = new WorkoutPlanDay
            {
                WorkoutPlanId = planId,
                DayNumber = source.DayNumber,
                Name = source.Name,
                Description = source.Description,
                IsRestDay = source.IsRestDay,
                EstimatedDurationMinutes = source.EstimatedDurationMinutes
            };
            day.Exercises = exercisesByDay[source.Id].Select(exercise => new WorkoutPlanExercise
            {
                Id = Guid.NewGuid(),
                WorkoutPlanDayId = day.Id,
                ExerciseId = exercise.ExerciseId,
                ExerciseOrder = exercise.ExerciseOrder,
                Sets = exercise.Sets,
                Reps = exercise.Reps,
                RestSeconds = exercise.RestSeconds,
                DurationSeconds = exercise.DurationSeconds,
                Notes = exercise.Notes
            }).ToList();
            return day;
        }).ToList();
    }
}
