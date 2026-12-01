using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class ExerciseFavouriteIntegrationTests
{
    [Fact]
    public async Task FavouritesArePrivateAndCanBeRemoved()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var otherMember = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(other, otherMember.Email);

        var plan = await member.GetFromJsonAsync<MemberWorkoutPlanDetailResponse>(
            "/api/member/workout-plans/active/details");
        var id = plan!.Days.SelectMany(day => day.Exercises).First().ExerciseId;
        const string library = "/api/exercise-library";
        var favourite = $"{library}/{id}/favourite";

        using var added = await member.PutAsync(favourite, null);
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
        using var repeated = await member.PutAsync(favourite, null);
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);

        var mine = await member.GetFromJsonAsync<List<ExerciseResponse>>($"{library}?favouritesOnly=true");
        var item = Assert.Single(mine!);
        Assert.Equal(id, item.Id);
        Assert.True(item.IsFavourite);
        var first = await member.GetFromJsonAsync<List<ExerciseResponse>>($"{library}?favouritesFirst=true&pageSize=1");
        Assert.Equal(id, Assert.Single(first!).Id);

        var theirs = await other.GetFromJsonAsync<List<ExerciseResponse>>($"{library}?favouritesOnly=true");
        Assert.Empty(theirs!);
        var detail = await other.GetFromJsonAsync<ExerciseResponse>($"{library}/{id}");
        Assert.False(detail!.IsFavourite);

        using var removed = await member.DeleteAsync(favourite);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var remaining = await member.GetFromJsonAsync<List<ExerciseResponse>>($"{library}?favouritesOnly=true");
        Assert.Empty(remaining!);
    }
}
