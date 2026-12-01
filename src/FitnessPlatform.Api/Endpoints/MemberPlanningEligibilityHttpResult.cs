namespace FitnessPlatform.Api.Endpoints;

internal static class MemberPlanningEligibilityHttpResult
{
    public static IResult AdultRequired() => Results.Json(new
    {
        Code = "ADULT_ELIGIBILITY_REQUIRED",
        Error = "Workout planning is available to members aged 18 or older. Review your date of birth in My profile."
    }, statusCode: StatusCodes.Status403Forbidden);
}