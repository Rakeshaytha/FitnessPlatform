using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class WorkoutAiConsentIntegrationTests
{
    [Fact]
    public async Task ConsentIsAccountScopedVersionedAndRevocable()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var secondDevice = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var first = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var second = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var path = "/" + WorkoutAiConsent.Path;

        using var unauthenticated = await member.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        await WorkoutSessionTestData.AuthenticateAsync(member, first.Email);
        await WorkoutSessionTestData.AuthenticateAsync(secondDevice, first.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, second.Email);

        var initial = await member.GetFromJsonAsync<WorkoutAiConsent>(path);
        Assert.NotNull(initial);
        Assert.Null(initial.Decision);
        Assert.Contains("Google Gemini", initial.AgreementText);

        using var outdated = await member.PutAsJsonAsync(path, new UpdateWorkoutAiConsent("old", "Agree"));
        Assert.Equal(HttpStatusCode.Conflict, outdated.StatusCode);
        using var invalid = await member.PutAsJsonAsync(path, new UpdateWorkoutAiConsent(initial.Version, "Maybe"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var agreed = await member.PutAsJsonAsync(path, new UpdateWorkoutAiConsent(initial.Version, "Agree"));
        agreed.EnsureSuccessStatusCode();
        var saved = await secondDevice.GetFromJsonAsync<WorkoutAiConsent>(path);
        Assert.NotNull(saved);
        Assert.True(saved.Agreed);
        Assert.NotNull(saved.DecidedAtUtc);
        Assert.Null((await other.GetFromJsonAsync<WorkoutAiConsent>(path))?.Decision);

        using var rejected = await secondDevice.PutAsJsonAsync(path, new UpdateWorkoutAiConsent(initial.Version, "Reject"));
        rejected.EnsureSuccessStatusCode();
        Assert.Equal("Reject", (await member.GetFromJsonAsync<WorkoutAiConsent>(path))?.Decision);

        using var missingWorkout = await member.PostAsJsonAsync(
            $"/api/member/workout-sessions/{Guid.NewGuid():D}/recap/explain", new { });
        Assert.Equal(HttpStatusCode.NotFound, missingWorkout.StatusCode);
    }

    [Fact]
    public async Task CompletedWorkoutWithoutSuggestedTargetStillRequiresAiConsent()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        var memberData = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var workout = await WorkoutSessionExecutionTestData.StartAsync(member, memberData);
        await WorkoutSessionExecutionTestData.SetStatusAsync(factory, workout.Session.Id, "Completed");
        await WorkoutSessionExecutionTestData.UpdateAsync(factory, workout.Session.Id, session =>
        {
            var exercise = session.Exercises.OrderBy(item => item.ExerciseOrder).First();
            for (var number = 1; number <= 2; number++)
            {
                var set = exercise.Sets.SingleOrDefault(item => item.SetNumber == number);
                if (set is null)
                {
                    set = new FitnessPlatform.Domain.Entities.WorkoutSessionSet
                    {
                        Id = Guid.NewGuid(), WorkoutSessionExerciseId = exercise.Id, SetNumber = number,
                        CreatedAtUtc = session.StartedAtUtc
                    };
                    exercise.Sets.Add(set);
                }
                set.SetType = "Working";
                set.Status = "Completed";
                set.CompletedAtUtc = set.UpdatedAtUtc = session.CompletedAtUtc!.Value;
                set.ActualWeightKg = 40;
                set.ActualReps = 10;
            }
        });

        var path = $"/api/member/workout-sessions/{workout.Session.Id:D}/recap/explain";
        using var withoutConsent = await member.PostAsJsonAsync(path, new { });
        withoutConsent.EnsureSuccessStatusCode();
        var blocked = await withoutConsent.Content.ReadFromJsonAsync<WorkoutAiExplanation>();
        Assert.NotNull(blocked);
        Assert.True(blocked.ConsentRequired);
        Assert.Null(blocked.Text);
    }
}
