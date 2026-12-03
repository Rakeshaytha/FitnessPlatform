using System.Linq.Expressions;
using FitnessPlatform.Application.Exercises;
using FitnessPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FitnessPlatform.Infrastructure.Persistence;

public sealed class ExerciseCatalogStore(FitnessPlatformDbContext db) : IExerciseCatalogStore
{
    public IQueryable<Exercise> ReadExercises => ReadAllExercises.Where(exercise => exercise.OwnerUserId == null);
    public IQueryable<Exercise> ReadAllExercises => db.Exercises.AsNoTracking();
    public IQueryable<ExerciseFavourite> Favourites => db.ExerciseFavourites.AsNoTracking();
    public IQueryable<ExerciseReviewAudit> ReviewAudits => db.ExerciseReviewAudits.AsNoTracking();

    public Task<Exercise?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.Exercises.FirstOrDefaultAsync(exercise => exercise.Id == id && exercise.OwnerUserId == null, cancellationToken);

    public Task<List<Exercise>> FindForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        db.Exercises.Where(exercise => exercise.OwnerUserId == null && ids.Contains(exercise.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string?>> GetReviewerEmailsAsync(Guid[] ids, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Email, cancellationToken);

    public Task<List<T>> ListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) =>
        query.ToListAsync(cancellationToken);

    public Task<T?> FirstAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) =>
        query.FirstOrDefaultAsync(cancellationToken);

    public Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken) =>
        query.CountAsync(cancellationToken);

    public Task<bool> AnyAsync<T>(IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken) =>
        query.AnyAsync(predicate, cancellationToken);

    public void AddExercise(Exercise exercise) => db.Exercises.Add(exercise);
    public void AddAudit(ExerciseReviewAudit audit) => db.ExerciseReviewAudits.Add(audit);
    public void AddFavourite(ExerciseFavourite favourite) => db.ExerciseFavourites.Add(favourite);

    public async Task RemoveFavouriteAsync(Guid userId, Guid exerciseId, CancellationToken cancellationToken) =>
        await db.ExerciseFavourites.Where(item => item.UserId == userId && item.ExerciseId == exerciseId)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}
