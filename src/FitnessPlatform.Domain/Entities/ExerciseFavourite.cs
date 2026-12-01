namespace FitnessPlatform.Domain.Entities;

public sealed class ExerciseFavourite
{
    public Guid UserId { get; set; }

    public Guid ExerciseId { get; set; }
}
