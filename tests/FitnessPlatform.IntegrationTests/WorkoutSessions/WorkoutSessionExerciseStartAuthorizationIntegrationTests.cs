using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class
    WorkoutSessionExerciseStartAuthorizationIntegrationTests
{
    [Fact]
    public async Task UnauthenticatedUser_ReturnsUnauthorized()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var memberClient =
            WorkoutSessionTestData.CreateClient(factory);

        using var anonymousClient =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, memberClient);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(memberClient, fixture);

        using var response = await anonymousClient.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                initial.Session.Id,
                initial.Exercises.First().Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                initial.Session.RowVersion));

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);

        await AssertSessionUnchangedAsync(factory, initial);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Trainer")]
    public async Task NonMemberRole_ReturnsForbidden(
        string role)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var memberClient =
            WorkoutSessionTestData.CreateClient(factory);

        using var restrictedClient =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, memberClient);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(memberClient, fixture);

        var restrictedUser = role switch
        {
            "Admin" => await WorkoutSessionTestData
                .CreateAdminAsync(factory),

            "Trainer" => await WorkoutSessionTestData
                .CreateTrainerAsync(factory),

            _ => throw new ArgumentOutOfRangeException(
                nameof(role))
        };

        await WorkoutSessionTestData.AuthenticateAsync(
            restrictedClient,
            restrictedUser.Email);

        using var response = await restrictedClient.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                initial.Session.Id,
                initial.Exercises.First().Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                initial.Session.RowVersion));

        Assert.Equal(
            HttpStatusCode.Forbidden,
            response.StatusCode);

        await AssertSessionUnchangedAsync(factory, initial);
    }

    [Fact]
    public async Task MemberWithoutProfile_ReturnsNotFound()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var ownerClient =
            WorkoutSessionTestData.CreateClient(factory);

        using var restrictedClient =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, ownerClient);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(ownerClient, fixture);

        var memberWithoutProfile =
            await WorkoutSessionTestData.CreateMemberAsync(
                factory,
                createProfile: false);

        Assert.Equal(
            Guid.Empty,
            memberWithoutProfile.ProfileId);

        await WorkoutSessionTestData.AuthenticateAsync(
            restrictedClient,
            memberWithoutProfile.Email);

        using var response = await restrictedClient.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                initial.Session.Id,
                initial.Exercises.First().Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                initial.Session.RowVersion));

        Assert.Equal(
            HttpStatusCode.NotFound,
            response.StatusCode);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        Assert.Equal(
            "Member profile not found.",
            json.RootElement.GetProperty("error").GetString());

        await AssertSessionUnchangedAsync(factory, initial);
    }

    [Fact]
    public async Task AnotherMembersSession_ReturnsNotFound()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var ownerClient =
            WorkoutSessionTestData.CreateClient(factory);

        using var otherClient =
            WorkoutSessionTestData.CreateClient(factory);

        var owner = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, ownerClient);

        var other = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, otherClient);

        Assert.NotEqual(
            owner.Member.ProfileId,
            other.Member.ProfileId);

        var ownerSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                ownerClient, owner);

        var otherSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                otherClient, other);

        using var response = await otherClient.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                ownerSession.Session.Id,
                ownerSession.Exercises.First().Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                ownerSession.Session.RowVersion));

        await AssertNotFoundAsync(
            response,
            "WORKOUT_SESSION_NOT_FOUND");

        await AssertSessionUnchangedAsync(
            factory, ownerSession);

        await AssertSessionUnchangedAsync(
            factory, otherSession);
    }

    [Fact]
    public async Task ExerciseFromAnotherMembersSession_ReturnsNotFound()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var firstClient =
            WorkoutSessionTestData.CreateClient(factory);

        using var secondClient =
            WorkoutSessionTestData.CreateClient(factory);

        var first = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, firstClient);

        var second = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(
                factory, secondClient);

        var firstSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                firstClient, first);

        var secondSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                secondClient, second);

        var foreignExercise =
            secondSession.Exercises.First();

        using var response = await firstClient.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                firstSession.Session.Id,
                foreignExercise.Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                firstSession.Session.RowVersion));

        await AssertNotFoundAsync(
            response,
            "WORKOUT_SESSION_EXERCISE_NOT_FOUND");

        await AssertSessionUnchangedAsync(
            factory, firstSession);

        await AssertSessionUnchangedAsync(
            factory, secondSession);
    }

    [Fact]
    public async Task ExerciseFromPreviousSession_ReturnsNotFound()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var previousSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                client, fixture);

        await WorkoutSessionExecutionTestData.SetStatusAsync(
            factory,
            previousSession.Session.Id,
            WorkoutSessionStatuses.Cancelled);

        var previousSnapshot =
            await WorkoutSessionExecutionTestData.GetAsync(
                client,
                previousSession.Session.Id);

        var currentSession =
            await WorkoutSessionExecutionTestData.StartAsync(
                client, fixture);

        Assert.NotEqual(
            previousSession.Session.Id,
            currentSession.Session.Id);

        Assert.Equal(
            previousSession.Session.UserProfileId,
            currentSession.Session.UserProfileId);

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData.ExerciseStartRoute(
                currentSession.Session.Id,
                previousSession.Exercises.First().Id),
            WorkoutSessionExecutionTestData.CreateConcurrencyRequest(
                currentSession.Session.RowVersion));

        await AssertNotFoundAsync(
            response,
            "WORKOUT_SESSION_EXERCISE_NOT_FOUND");

        await AssertSessionUnchangedAsync(
            factory, currentSession);

        await AssertSessionUnchangedAsync(
            factory, previousSnapshot);
    }

    [Fact]
    public async Task AuthorizedMember_CanStartOwnExercise()
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial =
            await WorkoutSessionExecutionTestData.StartAsync(
                client, fixture);

        var target = initial.Exercises.First();

        var result =
            await WorkoutSessionExecutionTestData.StartExerciseAsync(
                client,
                initial.Session.Id,
                target.Id,
                initial.Session.RowVersion);

        Assert.Equal(
            fixture.Member.ProfileId,
            result.Session.UserProfileId);

        var exercise = Assert.Single(
            result.Exercises,
            x => x.Id == target.Id);

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            exercise.Status);

        Assert.NotNull(exercise.StartedAtUtc);

        var persisted =
            await WorkoutSessionExecutionTestData.LoadAsync(
                factory,
                initial.Session.Id);

        Assert.Equal(
            fixture.Member.ProfileId,
            persisted.UserProfileId);

        Assert.Equal(
            result.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            WorkoutSessionExerciseStatuses.InProgress,
            Assert.Single(
                persisted.Exercises,
                x => x.Id == target.Id).Status);
    }

    private static async Task AssertNotFoundAsync(
        HttpResponseMessage response,
        string expectedCode)
    {
        Assert.Equal(
            HttpStatusCode.NotFound,
            response.StatusCode);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        Assert.Equal(
            expectedCode,
            json.RootElement.GetProperty("code").GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                json.RootElement.GetProperty("error").GetString()));
    }

    private static async Task AssertSessionUnchangedAsync(
        FitnessPlatformWebApplicationFactory factory,
        WorkoutSessionDetailResponse expected)
    {
        var persisted =
            await WorkoutSessionExecutionTestData.LoadAsync(
                factory,
                expected.Session.Id);

        Assert.Equal(
            expected.Session.UserProfileId,
            persisted.UserProfileId);

        Assert.Equal(
            expected.Session.Status,
            persisted.Status);

        Assert.Equal(
            expected.Session.RowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            expected.Session.UpdatedAtUtc,
            persisted.UpdatedAtUtc);

        Assert.Equal(
            expected.Session.CompletedAtUtc,
            persisted.CompletedAtUtc);

        Assert.Equal(
            expected.Session.CancelledAtUtc,
            persisted.CancelledAtUtc);

        Assert.Equal(
            expected.Session.PausedAtUtc,
            persisted.PausedAtUtc);

        Assert.Equal(
            expected.Session.Notes,
            persisted.Notes);

        Assert.Equal(
            expected.Exercises.Count,
            persisted.Exercises.Count);

        foreach (var expectedExercise in expected.Exercises)
        {
            var actualExercise = Assert.Single(
                persisted.Exercises,
                x => x.Id == expectedExercise.Id);

            Assert.Equal(
                expectedExercise.Status,
                actualExercise.Status);

            Assert.Equal(
                expectedExercise.StartedAtUtc,
                actualExercise.StartedAtUtc);

            Assert.Equal(
                expectedExercise.CompletedAtUtc,
                actualExercise.CompletedAtUtc);

            Assert.Equal(
                expectedExercise.SkippedAtUtc,
                actualExercise.SkippedAtUtc);

            Assert.Equal(
                expectedExercise.UpdatedAtUtc,
                actualExercise.UpdatedAtUtc);

            Assert.Equal(
                expectedExercise.Notes,
                actualExercise.Notes);

            Assert.Equal(
                expectedExercise.SkipReason,
                actualExercise.SkipReason);

            Assert.Equal(
                expectedExercise.Sets.Count,
                actualExercise.Sets.Count);
        }
    }
}