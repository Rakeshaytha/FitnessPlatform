namespace FitnessPlatform.Contracts.Profiles;

public sealed record RecordProductMilestone(string Event, string Platform);

public sealed record ProductMilestone(string Event, string Platform, DateTimeOffset RecordedAtUtc);
