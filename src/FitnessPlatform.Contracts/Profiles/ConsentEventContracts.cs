namespace FitnessPlatform.Contracts.Profiles;

public static class ConsentPurposes
{
    public const string TermsAndPrivacy = "terms-and-privacy";
    public const string AgeAttestation18Plus = "age-attestation-18-plus";
    public const string ProductAnalytics = "product-analytics";
    public const string WorkoutReminders = "workout-reminders";
    public const string AiWorkoutExplanations = "ai-workout-explanations";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        TermsAndPrivacy, AgeAttestation18Plus, ProductAnalytics, WorkoutReminders, AiWorkoutExplanations
    };
}

public sealed record RecordConsentEventRequest(
    string Purpose,
    string NoticeVersion,
    string Locale,
    bool Granted);

public sealed record ConsentEventRecord(
    Guid EventId,
    string Purpose,
    string NoticeVersion,
    string Locale,
    bool Granted,
    DateTimeOffset RecordedAtUtc);
