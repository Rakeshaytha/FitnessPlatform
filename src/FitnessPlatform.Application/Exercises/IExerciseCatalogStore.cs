using System.Linq.Expressions;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.Exercises;

public interface IExerciseCatalogStore
{
    IQueryable<Exercise> ReadExercises { get; }
    IQueryable<Exercise> ReadAllExercises => ReadExercises;
    IQueryable<ExerciseFavourite> Favourites { get; }
    IQueryable<ExerciseReviewAudit> ReviewAudits { get; }
    Task<Exercise?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken);
    Task<List<Exercise>> FindForUpdateAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, string?>> GetReviewerEmailsAsync(Guid[] ids, CancellationToken cancellationToken);
    Task<List<T>> ListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);
    Task<T?> FirstAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);
    Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken);
    Task<bool> AnyAsync<T>(IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken);
    void AddExercise(Exercise exercise);
    void AddAudit(ExerciseReviewAudit audit);
    void AddFavourite(ExerciseFavourite favourite);
    Task RemoveFavouriteAsync(Guid userId, Guid exerciseId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
