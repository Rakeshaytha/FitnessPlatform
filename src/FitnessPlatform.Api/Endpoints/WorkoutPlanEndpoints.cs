using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Api.Filters;
using Microsoft.EntityFrameworkCore;

using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.Application.WorkoutPlans;
namespace FitnessPlatform.Api.Endpoints;

public static class WorkoutPlanEndpoints
{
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
            IAdminTrainingStore store,
            CancellationToken cancellationToken) =>
        {
            const int pageSize = 25;
            var currentPage = page ?? 1;
            if (currentPage < 1 || ((long)currentPage - 1) * pageSize > int.MaxValue)
            {
                return Results.BadRequest(new { Error = "Invalid page number." });
            }

            return Results.Ok(await store.ListCatalogAsync(search, assignableOnly, pendingApprovalOnly,
                currentPage, pageSize, cancellationToken));
        })
        .WithName("ListAdminWorkoutPlans");

        group.MapPost("/", async (
            CreateWorkoutPlanRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
        {
            if (!PhotoUpload.TryNormalize(request.CoverPhoto, out var photo)) return Results.BadRequest(new { Error = PhotoUpload.Invalid });
            request.CoverPhoto = photo;
            return (await training.CreateWorkoutPlanAsync(request, cancellationToken)).ToHttpResult();
        })
        .WithName("CreateWorkoutPlan");

        // UPDATE WORKOUT PLAN
        group.MapPut("/{planId:guid}", async (
            Guid planId,
            UpdateWorkoutPlanRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
        {
            if (!PhotoUpload.TryNormalize(request.CoverPhoto, out var photo)) return Results.BadRequest(new { Error = PhotoUpload.Invalid });
            request.CoverPhoto = photo;
            return (await training.UpdateWorkoutPlanAsync(planId, request, cancellationToken)).ToHttpResult();
        })
        .WithName("UpdateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();
        // DEACTIVATE WORKOUT PLAN
        group.MapPatch("/{planId:guid}/deactivate", async (
            Guid planId,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.DeactivateAsync(planId, cancellationToken)).ToHttpResult())
        .WithName("DeactivateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // ADD WORKOUT DAY
        group.MapPost("/{planId:guid}/days", async (
            Guid planId,
            CreateWorkoutPlanDayRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.AddWorkoutPlanDayAsync(planId, request, cancellationToken)).ToHttpResult())
        .WithName("AddWorkoutPlanDay").AddEndpointFilter<SerializableTransactionFilter>();

        // UPDATE WORKOUT DAY
        group.MapPut("/{planId:guid}/days/{dayId:guid}", async (
            Guid planId,
            Guid dayId,
            UpdateWorkoutPlanDayRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.UpdateWorkoutPlanDayAsync(planId, dayId, request, cancellationToken)).ToHttpResult())
        .WithName("UpdateWorkoutPlanDay").AddEndpointFilter<SerializableTransactionFilter>();

        // DELETE WORKOUT DAY
        group.MapDelete("/{planId:guid}/days/{dayId:guid}", async (
            Guid planId,
            Guid dayId,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.DeleteWorkoutPlanDayAsync(planId, dayId, cancellationToken)).ToHttpResult())
        .WithName("DeleteWorkoutPlanDay").AddEndpointFilter<SerializableTransactionFilter>();

        // ADD EXERCISE TO WORKOUT DAY
        group.MapPost("/{planId:guid}/days/{dayId:guid}/exercises", async (
            Guid planId,
            Guid dayId,
            AddWorkoutPlanExerciseRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.AddWorkoutPlanExerciseAsync(planId, dayId, request, cancellationToken)).ToHttpResult())
        .WithName("AddWorkoutPlanExercise").AddEndpointFilter<SerializableTransactionFilter>();

        // UPDATE EXERCISE ASSIGNMENT IN WORKOUT DAY
        group.MapPut("/{planId:guid}/days/{dayId:guid}/exercises/{assignmentId:guid}", async (
            Guid planId,
            Guid dayId,
            Guid assignmentId,
            UpdateWorkoutPlanExerciseRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.UpdateWorkoutPlanExerciseAsync(planId, dayId, assignmentId, request, cancellationToken)).ToHttpResult())
        .WithName("UpdateWorkoutPlanExercise").AddEndpointFilter<SerializableTransactionFilter>();
        // DELETE EXERCISE ASSIGNMENT FROM WORKOUT DAY
        group.MapDelete("/{planId:guid}/days/{dayId:guid}/exercises/{assignmentId:guid}", async (
            Guid planId,
            Guid dayId,
            Guid assignmentId,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.DeleteWorkoutPlanExerciseAsync(planId, dayId, assignmentId, cancellationToken)).ToHttpResult())
        .WithName("DeleteWorkoutPlanExercise").AddEndpointFilter<SerializableTransactionFilter>();

        // REORDER EXERCISES WITHIN A WORKOUT DAY
        group.MapPut("/{planId:guid}/days/{dayId:guid}/exercises/reorder", async (
            Guid planId,
            Guid dayId,
            ReorderWorkoutPlanExercisesRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.ReorderWorkoutPlanExercisesAsync(planId, dayId, request, cancellationToken)).ToHttpResult())
        .WithName("ReorderWorkoutPlanExercises").AddEndpointFilter<SerializableTransactionFilter>();


        // GET WORKOUT PLAN DETAILS WITH DAYS AND EXERCISES
        group.MapGet("/{planId:guid}", async (
            Guid planId,
            IAdminTrainingStore store,
            CancellationToken cancellationToken) =>
        {
            var plan = await store.ReadDetailAsync(planId, cancellationToken);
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
            HttpContext httpContext,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.SubmitForReviewAsync(planId, cancellationToken,
                httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.User.FindFirst("sub")?.Value)).ToHttpResult())
        .WithName("SubmitWorkoutPlanForReview").AddEndpointFilter<SerializableTransactionFilter>();

        // APPROVE WORKOUT PLAN
        group.MapPost("/{planId:guid}/approve", async (
            Guid planId,
            ReviewCommentRequest? request,
            HttpContext httpContext,
            IConfiguration configuration,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.ApproveAsync(planId, request, cancellationToken,
                httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.User.FindFirst("sub")?.Value,
                configuration.GetValue("Cms:RequireIndependentReviewer", true))).ToHttpResult())
        .WithName("ApproveWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // EMERGENCY DISABLE WORKOUT PLAN
        group.MapPost("/{planId:guid}/emergency-disable", async (
            Guid planId,
            EmergencyDisableRequest request,
            HttpContext httpContext,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.EmergencyDisableAsync(planId, request,
                httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.User.FindFirst("sub")?.Value,
                cancellationToken)).ToHttpResult())
        .WithName("EmergencyDisableWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // WORKOUT PLAN GOVERNANCE AUDIT HISTORY
        group.MapGet("/{planId:guid}/audit-history", async (
            Guid planId,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.GetAuditHistoryAsync(planId, cancellationToken)).ToHttpResult())
        .WithName("GetWorkoutPlanAuditHistory");

        // REJECT WORKOUT PLAN
        group.MapPost("/{planId:guid}/reject", async (
            Guid planId,
            RejectWorkoutPlanRequest request,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.RejectAsync(planId, request, cancellationToken)).ToHttpResult())
        .WithName("RejectWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // RETURN WORKOUT PLAN FOR CORRECTION
        group.MapPost("/{planId:guid}/request-correction", async (
            Guid planId,
            ReviewCommentRequest request,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.RequestCorrectionAsync(planId, request, cancellationToken)).ToHttpResult())
        .WithName("RequestWorkoutPlanCorrection").AddEndpointFilter<SerializableTransactionFilter>();

        // REORDER WORKOUT DAYS WITHIN A WORKOUT PLAN
        group.MapPut("/{planId:guid}/days/reorder", async (
            Guid planId,
            ReorderWorkoutPlanDaysRequest request,
            AdminTrainingEditor training,
            CancellationToken cancellationToken) =>
            (await training.ReorderWorkoutPlanDaysAsync(planId, request, cancellationToken)).ToHttpResult())
        .WithName("ReorderWorkoutPlanDays").AddEndpointFilter<SerializableTransactionFilter>();

        // ACTIVATE WORKOUT PLAN
        group.MapPatch("/{planId:guid}/activate", async (
            Guid planId,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.ActivateAsync(planId, cancellationToken)).ToHttpResult())
        .WithName("ActivateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();
        // DUPLICATE WORKOUT PLAN
        group.MapPost("/{planId:guid}/duplicate", async (
            Guid planId,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.DuplicateAsync(planId, cancellationToken)).ToHttpResult())
        .WithName("DuplicateWorkoutPlan").AddEndpointFilter<SerializableTransactionFilter>();

        // CREATE NEW WORKOUT PLAN VERSION
        group.MapPost("/{planId:guid}/versions", async (
            Guid planId,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.CreateVersionAsync(planId, cancellationToken)).ToHttpResult())
        .WithName("CreateWorkoutPlanVersion").AddEndpointFilter<SerializableTransactionFilter>();

        // GET WORKOUT PLAN VERSION HISTORY
        group.MapGet("/{planId:guid}/versions", async (
            Guid planId,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.GetVersionHistoryAsync(planId, cancellationToken)).ToHttpResult())
        .WithName("GetWorkoutPlanVersionHistory");

        // GET A SPECIFIC WORKOUT PLAN VERSION
        group.MapGet("/{planId:guid}/versions/{versionNumber:int}", async (
            Guid planId,
            int versionNumber,
            AdminTrainingService training,
            CancellationToken cancellationToken) =>
            (await training.GetVersionAsync(planId, versionNumber, cancellationToken)).ToHttpResult())
               .WithName("GetWorkoutPlanSpecificVersion");

        return app;
    }

}
