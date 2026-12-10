namespace FitnessPlatform.Contracts.Administration;

public sealed record EmergencyDisableRequest(string IncidentReference, string Reason);

public sealed record ContentGovernanceAuditEntry(
    Guid Id,
    string Action,
    string PreviousStatus,
    string NewStatus,
    string? PerformedByUserId,
    DateTimeOffset PerformedAtUtc,
    string? IncidentReference = null,
    string? Comment = null);
