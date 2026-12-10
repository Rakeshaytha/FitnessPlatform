using FitnessPlatform.Application.WorkoutPlans;

namespace FitnessPlatform.UnitTests;

public sealed class MemberPlanningEligibilityTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("2008-12-07", false)]
    [InlineData("2008-12-06", true)]
    [InlineData("2008-12-05", true)]
    public void RequiresAnAdultDateOfBirth(string? dateOfBirth, bool expected)
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
        var birthDate = dateOfBirth is null
            ? (DateOnly?)null
            : DateOnly.ParseExact(dateOfBirth, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, MemberPlanningEligibility.IsAdult(birthDate, clock));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(" ", true)]
    [InlineData("Unknown", true)]
    [InlineData("Member reported a restriction", true)]
    [InlineData("None", false)]
    [InlineData(" none ", false)]
    public void RequiresReviewUnlessMemberExplicitlyReportsNone(string? answer, bool expected)
    {
        Assert.Equal(expected, MemberPlanningEligibility.RequiresSafetyReview(answer));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
