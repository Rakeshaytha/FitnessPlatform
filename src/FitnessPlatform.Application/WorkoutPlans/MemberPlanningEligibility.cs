namespace FitnessPlatform.Application.WorkoutPlans;

public static class MemberPlanningEligibility
{
    public static bool RequiresSafetyReview(string? screeningAnswer) =>
        !string.Equals(screeningAnswer?.Trim(), "None", StringComparison.OrdinalIgnoreCase);

    public static bool IsAdult(DateOnly? dateOfBirth, TimeProvider clock) =>
        dateOfBirth is { } birth && birth <= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddYears(-18);
}
