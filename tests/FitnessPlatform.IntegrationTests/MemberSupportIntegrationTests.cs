using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class MemberSupportIntegrationTests
{
    [Fact]
    public async Task MemberCanTrackOwnRequestAndOnlyStaffCanRespond()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        var owner = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var unrelated = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var administrator = await WorkoutSessionTestData.CreateUserAsync(factory, "Admin", createProfile: false);
        await WorkoutSessionTestData.AuthenticateAsync(member, owner.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, unrelated.Email);
        await WorkoutSessionTestData.AuthenticateAsync(admin, administrator.Email);

        const string memberPath = "/api/member/support";
        const string queue = "/api/admin/support";
        using var created = await member.PostAsJsonAsync(memberPath, new CreateSupportRequest("Workout logging", "Check the set logger."));
        created.EnsureSuccessStatusCode();
        var ticket = await created.Content.ReadFromJsonAsync<MemberSupportRequest>();
        Assert.NotNull(ticket);
        Assert.Equal("Open", ticket.Status);
        Assert.Equal("Workout logging", ticket.Category);
        Assert.Empty((await other.GetFromJsonAsync<MemberSupportRequest[]>(memberPath))!);

        var update = new UpdateSupportRequest("Resolved", "The instructions have been reviewed.");
        using var forbidden = await member.PutAsJsonAsync($"{queue}/{ticket.Reference}", update);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Contains((await admin.GetFromJsonAsync<MemberSupportRequest[]>(queue))!, item => item.Reference == ticket.Reference);
        using var updated = await admin.PutAsJsonAsync($"{queue}/{ticket.Reference}", update);
        updated.EnsureSuccessStatusCode();

        var tracked = Assert.Single((await member.GetFromJsonAsync<MemberSupportRequest[]>(memberPath))!);
        Assert.Equal("Resolved", tracked.Status);
        Assert.Equal(update.Reply, tracked.Reply);
        using var export = await member.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/member/privacy/export");
        Assert.Equal(ticket.Reference, Assert.Single(export!.RootElement.GetProperty("supportRequests").EnumerateArray())
            .GetProperty("reference").GetGuid());
    }
}
