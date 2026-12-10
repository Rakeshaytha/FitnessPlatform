namespace FitnessPlatform.Contracts.Profiles;

public sealed record WorkoutAiConsent(string Version, string? Decision, DateTimeOffset? DecidedAtUtc, bool Available)
{
    public const string Path = "api/member/privacy/ai-consent";
    public const string Agreement =
        "If you agree, RepPath sends the logged rep counts and, when available, the suggested rep target for this exercise to Google Gemini when you choose Explain with AI. " +
        "Gemini uses them to write a short explanation. Your name, email, exercise name, weight and workout notes stay in RepPath. " +
        "RepPath saves your choice on your account. You can withdraw in Settings > Privacy. Rejecting leaves the regular recap and workout logging available.";
    public const string ProviderTerms = "https://ai.google.dev/gemini-api/terms";
    public string AgreementText { get; init; } = Agreement;
    public string TermsUrl { get; init; } = ProviderTerms;
    public bool Agreed => Decision == "Agree";
}

public sealed record UpdateWorkoutAiConsent(string Version, string Decision);
public sealed record WorkoutAiExplanation(string? Text, bool ConsentRequired = false);
