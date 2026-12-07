using System.Net;
using System.Net.Http.Json;
using FitnessPlatform.Contracts.Profiles;
using System.Text.Json;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class MemberPrivacyIntegrationTests
{
    [Fact]
    public async Task ExportRequiresSignInAndIncludesOnlyTheMembersRecords()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var anonymous = WorkoutSessionTestData.CreateClient(factory);
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var first = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        var second = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, other);
        var own = await WorkoutSessionExecutionTestData.StartAsync(member, first);
        var unrelated = await WorkoutSessionExecutionTestData.StartAsync(other, second);

        const string path = "/api/member/privacy/export";
        using var unauthorized = await anonymous.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var response = await member.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = data.RootElement;
        var account = root.GetProperty("account");
        Assert.Equal(first.Member.Email, account.GetProperty("email").GetString());
        Assert.False(account.TryGetProperty("passwordHash", out _));
        Assert.False(account.TryGetProperty("securityStamp", out _));
        var workouts = root.GetProperty("workouts").EnumerateArray().ToArray();
        Assert.DoesNotContain(workouts, item => item.GetProperty("id").GetGuid() == unrelated.Session.Id);
        Assert.Equal(own.Session.Id, Assert.Single(workouts).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task OptionalAnalyticsDefaultsOffAndCanBeWithdrawnWithoutAffectingOtherMembers()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var other = WorkoutSessionTestData.CreateClient(factory);
        var first = await WorkoutSessionTestData.CreateMemberAsync(factory);
        var second = await WorkoutSessionTestData.CreateMemberAsync(factory);
        await WorkoutSessionTestData.AuthenticateAsync(member, first.Email);
        await WorkoutSessionTestData.AuthenticateAsync(other, second.Email);
        const string path = "/api/member/privacy/preferences";

        var initial = await member.GetFromJsonAsync<MemberPrivacyPreferences>(path);
        Assert.NotNull(initial);
        Assert.False(initial.ProductAnalyticsAllowed);
        Assert.Null(initial.UpdatedAtUtc);
        using var implicitChoice = await member.PutAsJsonAsync(path, new UpdateMemberPrivacyPreferences(null));
        Assert.Equal(HttpStatusCode.BadRequest, implicitChoice.StatusCode);

        using var consent = await member.PutAsJsonAsync(path, new UpdateMemberPrivacyPreferences(true));
        consent.EnsureSuccessStatusCode();
        var current = await member.GetFromJsonAsync<MemberPrivacyPreferences>(path);
        Assert.True(current?.ProductAnalyticsAllowed);
        Assert.NotNull(current?.UpdatedAtUtc);
        Assert.False((await other.GetFromJsonAsync<MemberPrivacyPreferences>(path))!.ProductAnalyticsAllowed);
        using var export = await member.GetFromJsonAsync<JsonDocument>("/api/member/privacy/export");
        Assert.True(export!.RootElement.GetProperty("privacyPreferences").GetProperty("productAnalyticsAllowed").GetBoolean());

        using var withdrawal = await member.PutAsJsonAsync(path, new UpdateMemberPrivacyPreferences(false));
        withdrawal.EnsureSuccessStatusCode();
        Assert.False((await member.GetFromJsonAsync<MemberPrivacyPreferences>(path))!.ProductAnalyticsAllowed);
    }
}
