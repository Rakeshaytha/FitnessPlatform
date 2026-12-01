namespace FitnessPlatform.Application.WorkoutPlans;

public static class MemberPlanningEligibility
{
    public static bool IsAdult(DateOnly? dateOfBirth, TimeProvider clock) =>
        dateOfBirth is { } birth && birth <= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddYears(-18);
}
