using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Contracts.WorkoutSessions;
using FitnessPlatform.IntegrationTests.WorkoutSessions;

namespace FitnessPlatform.IntegrationTests;

public sealed class PrivacySupportRemindersIntegrationTests
{
    [Fact]
    public async Task ConsentLedgerRecordsVersionedEventsAndAppearsInMemberExport()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);

        using var grantTerms = await member.PostAsJsonAsync("/api/member/privacy/consents",
            new RecordConsentEventRequest(ConsentPurposes.TermsAndPrivacy, "2026-12-ae-v1", "en-AE", true));
        grantTerms.EnsureSuccessStatusCode();

        using var grantAnalytics = await member.PostAsJsonAsync("/api/member/privacy/consents",
            new RecordConsentEventRequest(ConsentPurposes.ProductAnalytics, "2026-12-ae-v1", "en-AE", true));
        grantAnalytics.EnsureSuccessStatusCode();

        using var withdrawAnalytics = await member.PostAsJsonAsync("/api/member/privacy/consents",
            new RecordConsentEventRequest(ConsentPurposes.ProductAnalytics, "2026-12-ae-v1", "en-AE", false));
        withdrawAnalytics.EnsureSuccessStatusCode();

        var ledger = await member.GetFromJsonAsync<List<ConsentEventRecord>>("/api/member/privacy/consents");
        Assert.NotNull(ledger);
        Assert.True(ledger.Count >= 3);
        Assert.Contains(ledger, e => e.Purpose == ConsentPurposes.TermsAndPrivacy && e.Granted && e.NoticeVersion == "2026-12-ae-v1");
        Assert.Contains(ledger, e => e.Purpose == ConsentPurposes.ProductAnalytics && !e.Granted);

        var prefs = await member.GetFromJsonAsync<MemberPrivacyPreferences>("/api/member/privacy/preferences");
        Assert.False(prefs!.ProductAnalyticsAllowed);

        using var export = await member.GetFromJsonAsync<JsonDocument>("/api/member/privacy/export");
        Assert.True(export!.RootElement.TryGetProperty("consentHistory", out var history));
        Assert.True(history.GetArrayLength() >= 3);
    }

    [Fact]
    public async Task SupportTriageClassifiesSafetyAndAccessibilityAndFiltersAdminQueue()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        using var admin = WorkoutSessionTestData.CreateClient(factory);
        await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);
        await WorkoutSessionTestData.AuthenticateAsync(admin, TestIdentitySeeder.AdminEmail);

        using var safetyResp = await member.PostAsJsonAsync("/api/member/support",
            new CreateSupportRequest("Content concern", "Exercise cue caused discomfort."));
        safetyResp.EnsureSuccessStatusCode();
        var safetyTicket = (await safetyResp.Content.ReadFromJsonAsync<MemberSupportRequest>())!;
        Assert.Equal("SafetyUrgent", safetyTicket.Priority);
        Assert.False(string.IsNullOrWhiteSpace(safetyTicket.UrgentGuidance));

        using var a11yResp = await member.PostAsJsonAsync("/api/member/support",
            new CreateSupportRequest("Accessibility", "Focus ring unclear on timer button."));
        a11yResp.EnsureSuccessStatusCode();
        var a11yTicket = (await a11yResp.Content.ReadFromJsonAsync<MemberSupportRequest>())!;
        Assert.Equal("AccessibilityEscalation", a11yTicket.Priority);

        var urgentOnly = await admin.GetFromJsonAsync<List<MemberSupportRequest>>("/api/admin/support?priority=SafetyUrgent");
        Assert.Contains(urgentOnly!, r => r.Reference == safetyTicket.Reference);
        Assert.DoesNotContain(urgentOnly!, r => r.Reference == a11yTicket.Reference);
    }

    [Fact]
    public async Task ReminderScheduleValidatesAndSuppressesInAppPromptAfterCompletedWorkout()
    {
        using var factory = WorkoutSessionTestData.CreateFactory();
        using var member = WorkoutSessionTestData.CreateClient(factory);
        var fixture = await WorkoutSessionTestData.PrepareAssignedMemberAsync(factory, member);

        var today = DateTimeOffset.UtcNow.DayOfWeek;
        var currentMinute = DateTimeOffset.UtcNow.Hour * 60 + DateTimeOffset.UtcNow.Minute;
        var dueMinute = Math.Max(0, currentMinute - 5);

        using var badSchedule = await member.PutAsJsonAsync("/api/member/reminders/schedule",
            new WorkoutReminderSchedule(true, 18 * 60, [], 22 * 60, 7 * 60, "UTC"));
        Assert.Equal(HttpStatusCode.BadRequest, badSchedule.StatusCode);

        using var saveSchedule = await member.PutAsJsonAsync("/api/member/reminders/schedule",
            new WorkoutReminderSchedule(true, dueMinute, [today], 0, 0, "UTC"));
        saveSchedule.EnsureSuccessStatusCode();

        var beforeWorkout = await member.GetFromJsonAsync<WorkoutReminderEvaluationResponse>("/api/member/reminders/in-app-check");
        Assert.True(beforeWorkout!.ShouldPromptInApp);
        Assert.Equal("DUE_NOW", beforeWorkout.StatusCode);

        // Log a completed workout today -> in-app reminder is suppressed.
        using var log = await member.PostAsJsonAsync("/api/member/workout-sessions/log-exercise",
            new LogExerciseRequest(Guid.NewGuid(), fixture.Plan.StrengthExerciseId, "UTC", [new(Reps: 8, WeightKg: 20)]));
        log.EnsureSuccessStatusCode();

        var afterWorkout = await member.GetFromJsonAsync<WorkoutReminderEvaluationResponse>("/api/member/reminders/in-app-check");
        Assert.False(afterWorkout!.ShouldPromptInApp);
        Assert.Equal("SUPPRESSED_COMPLETED_TODAY", afterWorkout.StatusCode);
    }
}
