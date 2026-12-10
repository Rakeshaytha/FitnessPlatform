using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using System.Security.Claims;
using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Api.Filters;

namespace FitnessPlatform.Api.Endpoints;

public static class ExerciseEndpoints
{
    public static IEndpointRouteBuilder MapExerciseEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/exercises")
            .WithTags("Exercises")
            .RequireAuthorization(policy =>
                policy.RequireRole("Admin"));

        group.MapPut("/{id:guid}/tracking-mode", async (Guid id, ExerciseTrackingModeRequest request,
            ExerciseCatalogAdminService catalog, CancellationToken cancellationToken) =>
            (await catalog.SetTrackingModeAsync(id, request.TrackingMode, cancellationToken)).ToHttpResult())
            .AddEndpointFilter<SerializableTransactionFilter>();

        group.MapGet("/filter-options", async (ExerciseCatalogAdminService catalog, CancellationToken cancellationToken) =>
            Results.Ok(await catalog.FilterOptionsAsync(cancellationToken)));

        group.MapGet("/{id:guid}", async (
            Guid id,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.GetAsync(id, cancellationToken)).ToHttpResult())
        .WithName("GetExerciseById");

        group.MapPost("/", async (
            SaveExerciseRequest request,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
        {
            if (!PhotoUpload.TryNormalize(request.ImageUrl, out var photo) || !PhotoUpload.TryNormalize(request.EndImageUrl, out var endPhoto)) return Results.BadRequest(new { Error = PhotoUpload.Invalid });
            request.ImageUrl = photo;
            request.EndImageUrl = endPhoto;
            return (await catalog.CreateAsync(request, cancellationToken)).ToHttpResult();
        })
        .WithName("CreateExercise");

        group.MapPut("/{id:guid}", async (
            Guid id,
            SaveExerciseRequest request,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
        {
            if (!PhotoUpload.TryNormalize(request.ImageUrl, out var photo) || !PhotoUpload.TryNormalize(request.EndImageUrl, out var endPhoto)) return Results.BadRequest(new { Error = PhotoUpload.Invalid });
            request.ImageUrl = photo;
            request.EndImageUrl = endPhoto;
            return (await catalog.UpdateAsync(id, request, cancellationToken)).ToHttpResult();
        })
        .WithName("UpdateExercise").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapGet("/", async (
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
            bool? summaryOnly,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.SearchAsync(muscleGroup, exerciseType, uncategorizedOnly, equipment, difficultyLevel, trainingLocation, search, reviewStatus, activeOnly, page, pageSize, cancellationToken, summaryOnly == true)).ToHttpResult())
        .WithName("GetExercises");

        group.MapPost("/{id:guid}/submit-review", async (
            Guid id,
            HttpContext httpContext,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.SubmitForReviewAsync(id, httpContext.User.FindFirstValue("sub"), cancellationToken)).ToHttpResult())
        .WithName("SubmitExerciseForReview").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapPut("/{id:guid}/approve", async (
            Guid id,
            ReviewCommentRequest? request,
            HttpContext httpContext,
            IConfiguration configuration,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.ApproveAsync(id, request, httpContext.User.FindFirstValue("sub"), cancellationToken,
                configuration.GetValue("Cms:RequireIndependentReviewer", true))).ToHttpResult())
        .WithName("ApproveExercise").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapPut("/{id:guid}/{decision:regex(^(reject|request-correction)$)}", async (
            Guid id,
            string decision,
            ReviewCommentRequest? request,
            HttpContext httpContext,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.DecideReviewAsync(id, decision, request, httpContext.User.FindFirstValue("sub"), cancellationToken)).ToHttpResult())
        .WithName("DecideExerciseReview").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapPut("/{id:guid}/retire", async (
            Guid id,
            HttpContext httpContext,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.RetireAsync(id, httpContext.User.FindFirstValue("sub"), cancellationToken)).ToHttpResult())
        .WithName("RetireExercise").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapPost("/{id:guid}/emergency-disable", async (
            Guid id,
            EmergencyDisableRequest request,
            HttpContext httpContext,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.EmergencyDisableAsync(id, request, httpContext.User.FindFirstValue("sub"), cancellationToken)).ToHttpResult())
        .WithName("EmergencyDisableExercise").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapPut("/bulk/submit-review", async (
            BulkExerciseReviewRequest request,
            HttpContext httpContext,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.BulkSubmitAsync(request, httpContext.User.FindFirstValue("sub"), cancellationToken)).ToHttpResult())
        .WithName("BulkSubmitExercisesForReview").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapPut("/bulk/approve", async (
            BulkExerciseReviewRequest request,
            HttpContext httpContext,
            IConfiguration configuration,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.BulkApproveAsync(request, httpContext.User.FindFirstValue("sub"), cancellationToken,
                configuration.GetValue("Cms:RequireIndependentReviewer", true))).ToHttpResult())
        .WithName("BulkApproveExercises").AddEndpointFilter<SerializableTransactionFilter>();

        group.MapGet("/{id:guid}/audit-history", async (
            Guid id,
            ExerciseCatalogAdminService catalog,
            CancellationToken cancellationToken) =>
            (await catalog.ReadAuditHistoryAsync(id, cancellationToken)).ToHttpResult())
        .WithName("GetExerciseAuditHistory");
        return app;
    }

}
