using FitnessPlatform.Domain.Constants;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class
    WorkoutSessionExerciseStartValidationIntegrationTests
{
    [Theory]
    [InlineData("EmptySessionId",
        "INVALID_WORKOUT_SESSION_ID")]
    [InlineData("EmptyExerciseId",
        "INVALID_WORKOUT_SESSION_EXERCISE_ID")]
    public async Task EmptyIdentifiers_ReturnBadRequest(
        string scenario,
        string expectedCode)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises.First();

        var sessionId = scenario == "EmptySessionId"
            ? Guid.Empty
            : initial.Session.Id;

        var exerciseId = scenario == "EmptyExerciseId"
            ? Guid.Empty
            : target.Id;

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData
                .ExerciseStartRoute(sessionId, exerciseId),
            WorkoutSessionExecutionTestData
                .CreateConcurrencyRequest(
                    initial.Session.RowVersion));

        await AssertErrorAsync(
            response,
            HttpStatusCode.BadRequest,
            expectedCode);

        await AssertSessionUnchangedAsync(
            factory,
            initial.Session.Id,
            initial.Session.RowVersion);
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("Null")]
    [InlineData("Empty")]
    [InlineData("Whitespace")]
    [InlineData("InvalidBase64")]
    [InlineData("SevenBytes")]
    [InlineData("NineBytes")]
    [InlineData("NonCanonical")]
    public async Task InvalidRowVersion_ReturnsBadRequest(
        string scenario)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises.First();

        var requestBody = scenario switch
        {
            "Missing" => "{}",

            "Null" => "{\"rowVersion\":null}",

            "Empty" => "{\"rowVersion\":\"\"}",

            "Whitespace" => "{\"rowVersion\":\"   \"}",

            "InvalidBase64" =>
                "{\"rowVersion\":\"INVALID!!!\"}",

            "SevenBytes" => JsonSerializer.Serialize(new
            {
                rowVersion =
                    Convert.ToBase64String(new byte[7])
            }),

            "NineBytes" => JsonSerializer.Serialize(new
            {
                rowVersion =
                    Convert.ToBase64String(new byte[9])
            }),

            "NonCanonical" => JsonSerializer.Serialize(new
            {
                rowVersion = "AAAAAAAAAAB="
            }),

            _ => throw new ArgumentOutOfRangeException(
                nameof(scenario))
        };

        using var content = new StringContent(
            requestBody,
            Encoding.UTF8,
            "application/json");

        using var response = await client.PostAsync(
            WorkoutSessionExecutionTestData
                .ExerciseStartRoute(
                    initial.Session.Id,
                    target.Id),
            content);

        await AssertErrorAsync(
            response,
            HttpStatusCode.BadRequest,
            "INVALID_ROW_VERSION");

        await AssertSessionUnchangedAsync(
            factory,
            initial.Session.Id,
            initial.Session.RowVersion);
    }

    [Theory]
    [InlineData("MissingSession",
        "WORKOUT_SESSION_NOT_FOUND")]
    [InlineData("MissingExercise",
        "WORKOUT_SESSION_EXERCISE_NOT_FOUND")]
    [InlineData("MasterExerciseId",
        "WORKOUT_SESSION_EXERCISE_NOT_FOUND")]
    [InlineData("PlanExerciseId",
        "WORKOUT_SESSION_EXERCISE_NOT_FOUND")]
    public async Task InvalidResourceIdentifiers_ReturnNotFound(
        string scenario,
        string expectedCode)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises.First();

        var sessionId = scenario == "MissingSession"
            ? Guid.NewGuid()
            : initial.Session.Id;

        var exerciseId = scenario switch
        {
            "MissingExercise" => Guid.NewGuid(),

            "MasterExerciseId" => target.ExerciseId,

            "PlanExerciseId" => target.WorkoutPlanExerciseId!.Value,

            _ => target.Id
        };

        using var response = await client.PostAsJsonAsync(
            WorkoutSessionExecutionTestData
                .ExerciseStartRoute(
                    sessionId,
                    exerciseId),
            WorkoutSessionExecutionTestData
                .CreateConcurrencyRequest(
                    initial.Session.RowVersion));

        await AssertErrorAsync(
            response,
            HttpStatusCode.NotFound,
            expectedCode);

        await AssertSessionUnchangedAsync(
            factory,
            initial.Session.Id,
            initial.Session.RowVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"rowVersion\":")]
    public async Task InvalidRequestBody_ReturnsBadRequest(
        string requestBody)
    {
        using var factory =
            WorkoutSessionTestData.CreateFactory();

        using var client =
            WorkoutSessionTestData.CreateClient(factory);

        var fixture = await WorkoutSessionTestData
            .PrepareAssignedMemberAsync(factory, client);

        var initial = await WorkoutSessionExecutionTestData
            .StartAsync(client, fixture);

        var target = initial.Exercises.First();

        using var content = new StringContent(
            requestBody,
            Encoding.UTF8,
            "application/json");

        using var response = await client.PostAsync(
            WorkoutSessionExecutionTestData
                .ExerciseStartRoute(
                    initial.Session.Id,
                    target.Id),
            content);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        await AssertSessionUnchangedAsync(
            factory,
            initial.Session.Id,
            initial.Session.RowVersion);
    }

    private static async Task AssertErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode)
    {
        Assert.Equal(
            expectedStatus,
            response.StatusCode);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        Assert.Equal(
            expectedCode,
            json.RootElement
                .GetProperty("code")
                .GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                json.RootElement
                    .GetProperty("error")
                    .GetString()));
    }

    private static async Task AssertSessionUnchangedAsync(
        FitnessPlatformWebApplicationFactory factory,
        Guid sessionId,
        string originalRowVersion)
    {
        var persisted = await WorkoutSessionExecutionTestData
            .LoadAsync(factory, sessionId);

        Assert.Equal(
            WorkoutSessionStatuses.InProgress,
            persisted.Status);

        Assert.Equal(
            originalRowVersion,
            Convert.ToBase64String(persisted.RowVersion));

        Assert.Equal(
            WorkoutSessionTestData.DefaultUtcNow.UtcDateTime,
            persisted.UpdatedAtUtc);

        Assert.Equal(2, persisted.Exercises.Count);

        Assert.All(persisted.Exercises, exercise =>
        {
            Assert.Equal(
                WorkoutSessionExerciseStatuses.Pending,
                exercise.Status);

            Assert.Null(exercise.StartedAtUtc);
            Assert.Null(exercise.CompletedAtUtc);
            Assert.Null(exercise.SkippedAtUtc);
            Assert.Null(exercise.Notes);
            Assert.Null(exercise.SkipReason);

            Assert.Equal(
                WorkoutSessionTestData
                    .DefaultUtcNow.UtcDateTime,
                exercise.UpdatedAtUtc);

            Assert.Empty(exercise.Sets);
        });
    }
}