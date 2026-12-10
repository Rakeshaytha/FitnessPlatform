namespace FitnessPlatform.Domain.Entities;

public sealed class DeletedManualWorkout
{
    public Guid EntryId { get; set; }
    public Guid UserProfileId { get; set; }
}
