namespace FitnessPlatform.Contracts.Profiles;

public sealed record AccountDeletionStatus(Guid Reference, string Status, DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ConfirmedAtUtc, DateTimeOffset? ApplicationErasedAtUtc = null, DateTimeOffset? CompletedAtUtc = null);

public sealed record AccountDeletionConfirmation(Guid Reference, string Confirmation);
public sealed record AccountDeletionCompletion(Guid Reference, string Confirmation, bool ProcessorsVerified, bool BackupsVerified);

public sealed record AccountDeletionLookup(Guid Reference);

public sealed record AccountDeletionQueuePage(int Page, bool HasNextPage, List<AccountDeletionStatus> Requests);
