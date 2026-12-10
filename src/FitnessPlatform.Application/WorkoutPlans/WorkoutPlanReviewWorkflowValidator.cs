using System;
using System.Collections.Generic;
using System.Text;

namespace FitnessPlatform.Application.WorkoutPlans;

public static class WorkoutPlanReviewWorkflowValidator
{
    public static bool CanSubmitForReview(
     string reviewStatus,
     bool isActive)
    {
        return (reviewStatus == "Draft" ||
                reviewStatus == "Rejected") && isActive;
    }

    public static bool CanApprove(
        string reviewStatus,
        bool isActive)
    {
        return reviewStatus == "In Review" && isActive;
    }

    public static bool CanReject(
        string reviewStatus)
    {
        return reviewStatus == "In Review";
    }


    public static bool CanEdit(
        string reviewStatus,
        bool isActive)
    {
        return (reviewStatus == "Draft" ||
                reviewStatus == "Rejected") && isActive;
    }

    public static bool IsIndependentReviewer(
        string? submittedByUserId,
        string? reviewerUserId)
    {
        if (string.IsNullOrWhiteSpace(reviewerUserId))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(submittedByUserId))
        {
            return true;
        }

        return !string.Equals(
            submittedByUserId.Trim(),
            reviewerUserId.Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    public static string? ValidateEmergencyDisable(
        string? incidentReference,
        string? reason)
    {
        var incident = incidentReference?.Trim();
        if (string.IsNullOrWhiteSpace(incident) || incident.Length is < 3 or > 100)
        {
            return "An incident reference between 3 and 100 characters is required.";
        }

        var detail = reason?.Trim();
        if (string.IsNullOrWhiteSpace(detail) || detail.Length is < 5 or > 1000)
        {
            return "An emergency disable reason between 5 and 1000 characters is required.";
        }

        return null;
    }
}

