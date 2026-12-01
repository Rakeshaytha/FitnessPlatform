using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Infrastructure.Persistence;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using Microsoft.Extensions.DependencyInjection;

namespace FitnessPlatform.IntegrationTests;

public sealed class GymEquipmentIntegrationTests
{
    [Fact]
    public async Task GymAlternativesUseConfirmedEquipmentAndResetWhenTheGymChanges()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);

        var plan = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>("/api/member/workout-plans/active/details");
        var originalId = plan!.Days.SelectMany(day => day.Exercises).First().ExerciseId;
        var prefix = Guid.NewGuid().ToString("N");
        var match = new Exercise
        {
            Code = $"GYM-A-{prefix}", Name = "Dumbbell alternative", MuscleGroup = prefix,
            DifficultyLevel = "Beginner", TrainingLocation = "Gym", Equipment = "Dumbbells",
            ReviewStatus = "Approved"
        };
        var missingEquipment = new Exercise
        {
            Code = $"GYM-B-{prefix}", Name = "Bench alternative", MuscleGroup = prefix,
            DifficultyLevel = "Beginner", TrainingLocation = "Gym", Equipment = "Dumbbells, bench",
            ReviewStatus = "Approved"
        };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FitnessPlatformDbContext>();
            var original = await db.Exercises.FindAsync(originalId);
            original!.MuscleGroup = prefix;
            original.DifficultyLevel = "Beginner";
            original.Equipment = "Dumbbells";
            db.Exercises.AddRange(match, missingEquipment);
            await db.SaveChangesAsync();
        }

        const string route = "/api/member/gyms";
        using var preferred = await member.PutAsJsonAsync(route + "/preferred", new SaveGymRequest("Gym A"));
        Assert.Equal(HttpStatusCode.NoContent, preferred.StatusCode);
        using var saved = await member.PutAsJsonAsync(route + "/equipment", new SaveGymEquipmentRequest("Gym A", ["Dumbbells"]));
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        var alternatives = $"{route}/alternatives/{originalId}";
        var unconfirmed = await member.GetFromJsonAsync<GymExerciseAlternatives>(alternatives);
        Assert.NotNull(unconfirmed!.Notice);
        Assert.Empty(unconfirmed.Exercises);

        using var intake = await member.PutAsJsonAsync("/api/member/planning-intake?preserveGym=true",
            new MemberPlanningIntake("None", "None", null));
        intake.EnsureSuccessStatusCode();
        var config = await member.GetFromJsonAsync<GymEquipmentResponse>(route + "/equipment");
        Assert.Equal("Gym A", config!.GymName);
        Assert.Single(config.AvailableEquipment);

        using var preferences = await member.PutAsJsonAsync(
            $"/api/profiles/{fixture.Member.ProfileId}/workout-preferences",
            new { TrainingLocation = "Gym", ExperienceLevel = "Beginner", DaysPerWeek = 3, SessionDurationMinutes = 45 });
        preferences.EnsureSuccessStatusCode();
        var recommendations = await member.GetFromJsonAsync<MemberPlanSuggestions>("/api/member/planning-suggestions");
        Assert.NotNull(recommendations);
        Assert.Equal("Gym A", recommendations.GymName);
        Assert.DoesNotContain(recommendations.Exercises, item => item.Id == missingEquipment.Id);

        var suggestions = await member.GetFromJsonAsync<GymExerciseAlternatives>(alternatives);
        Assert.Equal(match.Id, Assert.Single(suggestions!.Exercises).Id);

        using var changed = await member.PutAsJsonAsync(route + "/preferred", new SaveGymRequest("Gym B"));
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        var newGym = await member.GetFromJsonAsync<GymEquipmentResponse>(route + "/equipment");
        Assert.Equal("Gym B", newGym!.GymName);
        Assert.Empty(newGym.AvailableEquipment);
        using var stale = await member.PutAsJsonAsync(route + "/equipment", new SaveGymEquipmentRequest("Gym A", ["Dumbbells"]));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }
}
