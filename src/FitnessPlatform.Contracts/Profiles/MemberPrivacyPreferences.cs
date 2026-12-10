namespace FitnessPlatform.Contracts.Profiles;

public sealed record MemberPrivacyPreferences(bool ProductAnalyticsAllowed = false, DateTimeOffset? UpdatedAtUtc = null);
public sealed record UpdateMemberPrivacyPreferences(bool? ProductAnalyticsAllowed);
