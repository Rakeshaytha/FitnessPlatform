namespace FitnessPlatform.Domain.Entities;

public sealed class AccountDeletionRequest
{
    public Guid Reference { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset RequestedAtUtc { get; set; }
    public DateTimeOffset? ConfirmedAtUtc { get; set; }
    public DateTimeOffset? ApplicationErasedAtUtc { get; set; }
    public Guid? ApplicationErasedBy { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public Guid? CompletedBy { get; set; }
}
