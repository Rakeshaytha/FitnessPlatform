namespace FitnessPlatform.Contracts.Administration;

public sealed record MarketPublishingState(string Market, bool Exercises, bool WorkoutTemplates, bool Nutrition,
    DateTimeOffset? UpdatedAtUtc = null);

public sealed record UpdateMarketPublishing(bool? Exercises, bool? WorkoutTemplates, bool? Nutrition);

public sealed record MarketPublishingAudit(Guid OfficerId, MarketPublishingState Before, MarketPublishingState After);
