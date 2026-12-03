using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.Exercises;

public sealed class MemberExerciseCreator(IExerciseCatalogStore store, TimeProvider clock)
{
    public async Task<(Guid Id, string? Error)> CreateAsync(Guid userId, CreateMemberExercise request, CancellationToken ct)
    {
        var name = request.Name?.Trim();
        var muscle = request.MuscleGroup?.Trim();
        var equipment = request.Equipment?.Trim();
        var notes = request.Instructions?.Trim();
        var image = request.ImageUrl?.Trim();
        if (name is not { Length: >= 1 and <= 100 } || muscle is not { Length: >= 1 and <= 50 } ||
            equipment is not { Length: >= 1 and <= 50 } || notes?.Length > 1000 ||
            request.TrainingLocation is not ("Gym" or "Home" or "Mixed") ||
            request.ExerciseType is not ("Strength" or "Cardio" or "Mobility"))
            return (Guid.Empty, "Enter a name, muscle group, equipment, location and exercise type.");
        if (!string.IsNullOrEmpty(image) && (image.Length > 1000 ||
            !Uri.TryCreate(image, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            return (Guid.Empty, "Enter an HTTPS image URL or leave it blank.");

        var id = Guid.NewGuid();
        var now = clock.GetUtcNow().UtcDateTime;
        store.AddExercise(new Exercise
        {
            Id = id, OwnerUserId = userId, Code = $"MEM-{id:N}", Name = name,
            MuscleGroup = muscle, Equipment = equipment, TrainingLocation = request.TrainingLocation,
            ExerciseType = request.ExerciseType, DifficultyLevel = "Beginner", Instructions = notes ?? "",
            ImageUrl = string.IsNullOrEmpty(image) ? null : image, CreatedAtUtc = now, UpdatedAtUtc = now
        });
        await store.SaveChangesAsync(ct);
        return (id, null);
    }
}
