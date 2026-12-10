using System.Net;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.UnitTests;

public sealed class OfflineSyncPolicyTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.Conflict, false)]
    public void ClassifiesTransientStatuses(HttpStatusCode? status, bool expected)
    {
        Assert.Equal(expected, OfflineSyncPolicy.IsTransientStatus(status));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.Conflict, true)]
    [InlineData(HttpStatusCode.Gone, true)]
    [InlineData(HttpStatusCode.UnprocessableEntity, true)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    [InlineData(null, false)]
    public void ClassifiesUserResolutionStatuses(HttpStatusCode? status, bool expected)
    {
        Assert.Equal(expected, OfflineSyncPolicy.RequiresUserResolution(status));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(3, 40)]
    [InlineData(4, 60)]
    [InlineData(10, 60)]
    [InlineData(-1, 5)]
    public void ComputesCappedExponentialBackoff(int failures, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), OfflineSyncPolicy.RetryDelay(failures));
    }

    [Fact]
    public void PrefersServerErrorMessageWhenPresent()
    {
        Assert.Equal(
            "The saved plan version no longer matches this assignment.",
            OfflineSyncPolicy.DescribeIssue(HttpStatusCode.Conflict, "  The saved plan version no longer matches this assignment.  "));
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "server version")]
    [InlineData(HttpStatusCode.NotFound, "no longer available")]
    [InlineData(HttpStatusCode.BadRequest, "could not be validated")]
    public void ProvidesFallbackDescriptionWhenServerMessageMissing(HttpStatusCode status, string expectedFragment)
    {
        var description = OfflineSyncPolicy.DescribeIssue(status, null);
        Assert.Contains(expectedFragment, description, StringComparison.OrdinalIgnoreCase);
    }
}
