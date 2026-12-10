namespace FitnessPlatform.Contracts.Profiles;

public static class MemberSupportCategories
{
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
    {
        "General", "Account and sign-in", "Workout logging", "Workout plans and scheduling",
        "Exercise library", "Sync and connected devices", "Accessibility", "Feature suggestion", "Content concern"
    });
}

public sealed record CreateSupportRequest(string Category, string Message);
public sealed record UpdateSupportRequest(string Status, string? Reply);
public sealed record MemberSupportRequest(Guid Reference, string Category, string Message,
    string Status, string? Reply, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc,
    string Priority = "Normal", string? UrgentGuidance = null);
