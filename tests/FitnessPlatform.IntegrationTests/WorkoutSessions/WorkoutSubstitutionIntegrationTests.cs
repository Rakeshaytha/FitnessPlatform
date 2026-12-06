using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests.WorkoutSessions;

public sealed class WorkoutSubstitutionIntegrationTests
{
    [Fact]
    public async Task SubstituteRequiresScreeningAndEquipmentAndPreservesPlan()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var client = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, client);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
        var original = await db.Exercises.SingleAsync(exercise => exercise.Id == fixture.Plan.StrengthExerciseId);
        var movement = Guid.NewGuid().ToString("N");
        original.MovementPattern = movement;
        original.TrackingMode = "Strength";
        var replacement = new Exercise
        {
            Code = $"SUB-{movement}",
            Name = "Test substitution",
            MuscleGroup = original.MuscleGroup,
            DifficultyLevel = original.DifficultyLevel,
            TrainingLocation = "Mixed",
            MovementPattern = movement,
            TrackingMode = "Strength",
            Equipment = "Dumbbell",
            ReviewStatus = "Approved"
        };
        db.Exercises.Add(replacement);
        await db.SaveChangesAsync();

        var initial = await WorkoutSessionExecutionTestData.StartAsync(client, fixture);
        var exercise = Assert.Single(initial.Exercises, item => item.ExerciseId == original.Id);
        var route = $"/api/member/workout-sessions/{initial.Session.Id}/exercises/{exercise.Id}/substitutions";
        var profile = await db.UserProfiles.SingleAsync(item => item.Id == fixture.Member.ProfileId);
        profile.PlanningInjuries = "Movement restriction";
        await db.SaveChangesAsync();
        using var blocked = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        profile.PlanningInjuries = "None";
        await db.SaveChangesAsync();
        var master = await client.GetFromJsonAsync<WorkoutSubstitutionMaster>(route + "?master=true");
        Assert.Equal(movement, master!.MovementPattern);
        Assert.Equal("Dumbbell", Assert.Single(master.Equipment));
        Assert.Empty((await client.GetFromJsonAsync<List<GymExerciseOption>>(route))!);
        var choices = await client.GetFromJsonAsync<List<GymExerciseOption>>(route + "?equipment=Dumbbell");
        Assert.Equal(replacement.Id, Assert.Single(choices!).Id);

        var request = new ApplyWorkoutSubstitutionRequest(replacement.Id, initial.Session.RowVersion, ["Dumbbell"]);
        using var saved = await client.PostAsJsonAsync(route, request);
        saved.EnsureSuccessStatusCode();
        var result = await saved.Content.ReadFromJsonAsync<WorkoutSessionDetailResponse>();
        var substituted = Assert.Single(result!.Exercises, item => item.Id == exercise.Id);
        Assert.Equal(replacement.Id, substituted.ExerciseId);
        Assert.Equal(exercise.WorkoutPlanExerciseId, substituted.WorkoutPlanExerciseId);
        var originalAssignment = await db.WorkoutPlanExercises.AsNoTracking()
            .SingleAsync(item => item.Id == exercise.WorkoutPlanExerciseId);
        Assert.Equal(original.Id, originalAssignment.ExerciseId);

        using var stale = await client.PostAsJsonAsync(route, request);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }
}
