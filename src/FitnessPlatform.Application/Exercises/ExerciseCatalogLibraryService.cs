using FitnessPlatform.Contracts.Administration;
using FitnessPlatform.Contracts.Exercises;
using FitnessPlatform.Contracts.Profiles;
using FitnessPlatform.Domain.Entities;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Contracts.WorkoutSessions;

namespace FitnessPlatform.Application.Exercises;

public sealed class ExerciseCatalogLibraryService(IExerciseCatalogStore store)
{
    private IQueryable<Exercise> AvailableExercises =>
        store.ReadExercises.Where(exercise => exercise.IsActive && exercise.ReviewStatus == "Approved");

    private IQueryable<Exercise> ForMember(Guid? userId) => userId is Guid owner
        ? store.ReadAllExercises.Where(exercise => exercise.IsActive &&
            (exercise.OwnerUserId == owner || (exercise.OwnerUserId == null && exercise.ReviewStatus == "Approved")))
        : AvailableExercises;

    public Task<List<ExerciseGroupTile>> GetGroupTilesAsync(Guid? userId, CancellationToken ct) =>
        store.ListAsync(ForMember(userId).Where(exercise => exercise.MuscleGroup != "")
            .GroupBy(exercise => exercise.MuscleGroup)
            .OrderBy(group => group.Key)
            .Select(group => new ExerciseGroupTile(group.Key, group
                .Where(exercise => exercise.ImageUrl != null && exercise.ImageUrl != "")
                .OrderBy(exercise => exercise.Name).ThenBy(exercise => exercise.Id)
                .Select(exercise => exercise.ImageUrl).FirstOrDefault()) { ExerciseCount = group.Count() }), ct);

    public async Task<bool> AreAvailableAsync(IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken, Guid? userId = null)
    {
        var distinctIds = exerciseIds.Distinct().ToArray();
        return await store.CountAsync(ForMember(userId).Where(exercise => distinctIds.Contains(exercise.Id)), cancellationToken)
            == distinctIds.Length;
    }

    public async Task<ExerciseAvailability> GetAvailabilityAsync(Guid id, CancellationToken cancellationToken)
    {
        var exercise = await store.FirstAsync(store.ReadExercises.Where(exercise => exercise.Id == id)
            .Select(exercise => new { exercise.IsActive, exercise.ReviewStatus }), cancellationToken);
        if (exercise is null) return ExerciseAvailability.Missing;
        return exercise.IsActive && exercise.ReviewStatus == "Approved"
            ? ExerciseAvailability.Available : ExerciseAvailability.Unavailable;
    }

    public async Task<List<PlanningExercise>> RecommendAsync(string experienceLevel, string trainingLocation, CancellationToken cancellationToken,
        IReadOnlyCollection<string>? equipment = null)
    {
        var candidates = AvailableExercises.Where(exercise => exercise.DifficultyLevel == experienceLevel &&
                (trainingLocation == "Mixed" || exercise.TrainingLocation == trainingLocation));
        if (equipment is null)
            return await store.ListAsync(candidates.OrderBy(exercise => exercise.Name).ThenBy(exercise => exercise.Id)
                .Take(12).Select(exercise => new PlanningExercise(exercise.Id, exercise.Name)), cancellationToken);

        var confirmed = equipment.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var options = await store.ListAsync(candidates.Select(exercise => new { exercise.Id, exercise.Name, exercise.Equipment }),
            cancellationToken);
        return options.Where(exercise => ExerciseEquipment.Fits(exercise.Equipment, confirmed))
            .OrderBy(exercise => exercise.Name, StringComparer.OrdinalIgnoreCase).ThenBy(exercise => exercise.Id)
            .Take(12).Select(exercise => new PlanningExercise(exercise.Id, exercise.Name)).ToList();
    }

    public async Task<string[]> EquipmentOptionsAsync(CancellationToken ct)
    {
        var values = await store.ListAsync(store.ReadExercises.Where(exercise => exercise.IsActive)
            .Select(exercise => exercise.Equipment).Distinct(), ct);
        return values.SelectMany(ExerciseEquipment.Items).Where(ExerciseEquipment.IsRequired)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<List<GymExerciseOption>?> FindEquipmentAlternativesAsync(Guid exerciseId,
        IReadOnlyCollection<string> equipment, CancellationToken ct)
    {
        var original = await store.FirstAsync(AvailableExercises.Where(exercise => exercise.Id == exerciseId)
            .Select(exercise => new { exercise.MuscleGroup, exercise.DifficultyLevel, exercise.TrainingLocation }), ct);
        if (original is null) return null;
        if (string.IsNullOrWhiteSpace(original.MuscleGroup)) return [];

        var options = await store.ListAsync(AvailableExercises.Where(exercise => exercise.Id != exerciseId &&
                exercise.MuscleGroup == original.MuscleGroup && exercise.DifficultyLevel == original.DifficultyLevel &&
                (exercise.TrainingLocation == "Gym" || exercise.TrainingLocation == "Mixed" ||
                 exercise.TrainingLocation == original.TrainingLocation))
            .OrderBy(exercise => exercise.Name).ThenBy(exercise => exercise.Id)
            .Select(exercise => new GymExerciseOption(exercise.Id, exercise.Name, exercise.Equipment, exercise.ExerciseType, exercise.TrackingMode)), ct);
        var confirmed = equipment.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return options.Where(option => ExerciseEquipment.Fits(option.Equipment, confirmed)).Take(12).ToList();
    }

    public async Task<List<GymExerciseOption>> FindWorkoutSubstitutionsAsync(Exercise original, string location,
        IReadOnlyCollection<string> equipment, CancellationToken ct, int? plannedDuration = null)
    {
        var options = await WorkoutSubstitutionCandidatesAsync(original, location, plannedDuration, ct);
        var confirmed = equipment.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return options.Where(option => ExerciseEquipment.Fits(option.Equipment, confirmed)).Take(12).ToList();
    }

    public async Task<WorkoutSubstitutionMaster> GetWorkoutSubstitutionMasterAsync(Exercise original, string location,
        int? plannedDuration, CancellationToken ct)
    {
        var options = await WorkoutSubstitutionCandidatesAsync(original, location, plannedDuration, ct);
        var equipment = options.SelectMany(option => ExerciseEquipment.Items(option.Equipment))
            .Where(ExerciseEquipment.IsRequired).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToList();
        return new(original.MovementPattern, equipment);
    }

    private async Task<List<GymExerciseOption>> WorkoutSubstitutionCandidatesAsync(Exercise original, string location,
        int? plannedDuration, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(original.MuscleGroup) || string.IsNullOrWhiteSpace(original.MovementPattern))
            return [];

        var options = await store.ListAsync(AvailableExercises.Where(candidate => candidate.OwnerUserId == null &&
                candidate.Id != original.Id && candidate.MuscleGroup == original.MuscleGroup &&
                candidate.MovementPattern == original.MovementPattern && candidate.DifficultyLevel == original.DifficultyLevel &&
                (location == "Mixed" || candidate.TrainingLocation == location || candidate.TrainingLocation == "Mixed"))
            .OrderBy(candidate => candidate.Name).ThenBy(candidate => candidate.Id)
            .Select(candidate => new GymExerciseOption(candidate.Id, candidate.Name, candidate.Equipment,
                candidate.ExerciseType, candidate.TrackingMode)), ct);
        var mode = ExerciseLoggingDefaults.ResolveMode(original.Name, original.ExerciseType, original.Equipment,
            original.TrackingMode, plannedDuration);
        return options.Where(option => ExerciseLoggingDefaults.ResolveMode(option.Name, option.ExerciseType,
            option.Equipment, option.TrackingMode, plannedDuration) == mode).ToList();
    }

    public Task<ExerciseFilterOptions> FilterOptionsAsync(CancellationToken cancellationToken) =>
        ExerciseFilterOptionsQuery.LoadAsync(store, AvailableExercises, cancellationToken);

    public async Task<ExerciseCatalogResult> SearchAsync(
        string? search,
        string? muscleGroup,
        string? exerciseType,
        string? equipment,
        string? difficultyLevel,
        string? trainingLocation,
        bool? favouritesOnly,
        bool? favouritesFirst,
        Guid? userId,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken,
        string? bodyPart = null, bool wearableOnly = false, string? supportingMuscle = null, bool includePageInfo = false)
    {
        var query = ForMember(userId);
        if (!string.IsNullOrWhiteSpace(bodyPart))
        {
            var groups = ExerciseBodyRegion.MuscleGroups(bodyPart);
            if (groups.Length == 0)
                return ExerciseCatalogResult.BadRequest("Choose a valid body part.");
            query = query.Where(exercise => groups.Contains(exercise.MuscleGroup.Trim().ToLower()));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchText = search.Trim();

            query = query.Where(x =>
                x.Name.Contains(searchText) ||
                x.Code.Contains(searchText));
        }

        if (!string.IsNullOrWhiteSpace(muscleGroup))
        {
            var muscleGroupText = muscleGroup.Trim();

            query = query.Where(x =>
                x.MuscleGroup == muscleGroupText);
        }

        if (!string.IsNullOrWhiteSpace(supportingMuscle))
        {
            var tag = "," + supportingMuscle.Trim().ToLowerInvariant().Replace("_", " ") + ",";
            query = query.Where(exercise => exercise.SecondaryMuscles != null &&
                ("," + exercise.SecondaryMuscles.ToLower().Replace("_", " ").Replace(";", ",")
                    .Replace(", ", ",").Replace(" ,", ",").Trim() + ",").Contains(tag));
        }

        if (!string.IsNullOrWhiteSpace(equipment))
        {
            var equipmentText = equipment.Trim();

            query = query.Where(x =>
                x.Equipment == equipmentText);
        }

        if (!string.IsNullOrWhiteSpace(difficultyLevel))
        {
            var difficultyLevelText = difficultyLevel.Trim();

            query = query.Where(x =>
                x.DifficultyLevel == difficultyLevelText);
        }

        if (!string.IsNullOrWhiteSpace(trainingLocation))
        {
            var trainingLocationText = trainingLocation.Trim();

            query = query.Where(x =>
                x.TrainingLocation == trainingLocationText ||
                (x.TrainingLocation == "Mixed" && (trainingLocationText == "Home" || trainingLocationText == "Gym")));
        }

        if (!string.IsNullOrWhiteSpace(exerciseType))
        {
            var type = exerciseType.Trim();
            query = query.Where(exercise => exercise.ExerciseType == type);
        }

        if (wearableOnly)
        {
            var fragments = WearableExercise.NameFragments();
            query = query.Where(exercise =>
                exercise.TrackingMode != "Strength" && exercise.TrackingMode != "Bodyweight" && exercise.TrackingMode != "Hold" &&
                (exercise.TrackingMode == "Cardio" || exercise.ExerciseType == null || exercise.ExerciseType.ToLower() == "cardio") &&
                fragments.Any(fragment => exercise.Name.ToLower().Contains(fragment)));
        }

        var favourites = store.Favourites.Where(item => item.UserId == userId);
        var rows = from exercise in query
                   join favourite in favourites on exercise.Id equals favourite.ExerciseId into matches
                   from favourite in matches.DefaultIfEmpty()
                   select new { exercise.Id, exercise.Name, IsFavourite = favourite != null };

        if (favouritesOnly == true)
            rows = rows.Where(row => row.IsFavourite);

        var orderedQuery = (favouritesFirst == true ? rows.OrderByDescending(row => row.IsFavourite).ThenBy(row => row.Name)
                : rows.OrderBy(row => row.Name))
            .ThenBy(row => row.Id)
            .AsQueryable();

        int? totalPages = null;
        if (includePageInfo || page.HasValue || pageSize.HasValue)
        {
            var currentPage = page ?? 1;
            var currentPageSize = pageSize ?? 20;

            if (currentPage < 1)
            {
                return ExerciseCatalogResult.BadRequest(
                    "Page must be greater than or equal to 1.");
            }

            if (currentPageSize < 1 || currentPageSize > 100)
            {
                return ExerciseCatalogResult.BadRequest(
                    "Page size must be between 1 and 100.");
            }

            var skip = ((long)currentPage - 1) * currentPageSize;

            if (skip > int.MaxValue)
            {
                return ExerciseCatalogResult.BadRequest(
                    "Requested page exceeds the supported range.");
            }

            if (includePageInfo)
            {
                var total = await store.CountAsync(rows, cancellationToken);
                totalPages = (int)Math.Ceiling((double)total / currentPageSize);
            }

            orderedQuery = orderedQuery
                .Skip((int)skip)
                .Take(currentPageSize);
        }

        var ordered = await store.ListAsync(orderedQuery, cancellationToken);
        var exercises = new List<ExerciseResponse>(ordered.Count);
        foreach (var batch in ordered.Chunk(100))
        {
            var ids = batch.Select(row => row.Id).ToArray();
            var details = await store.ListAsync(ForMember(userId).Where(exercise => ids.Contains(exercise.Id))
                .Select(exercise => new ExerciseResponse
                {
                    Id = exercise.Id,
                    Code = exercise.Code,
                    Name = exercise.Name,
                    Description = exercise.Description,
                    MuscleGroup = exercise.MuscleGroup,
                    ExerciseType = exercise.ExerciseType,
                    TrackingMode = exercise.TrackingMode,
                    ExerciseSubcategory = exercise.ExerciseSubcategory,
                    PrimaryMuscles = exercise.PrimaryMuscles,
                    SecondaryMuscles = exercise.SecondaryMuscles,
                    MovementPattern = exercise.MovementPattern,
                    DefaultSets = exercise.DefaultSets,
                    DefaultReps = exercise.DefaultReps,
                    DefaultDurationMinutes = exercise.DefaultDurationMinutes,
                    DefaultRestSeconds = exercise.DefaultRestSeconds,
                    MetValue = exercise.MetValue,
                    Equipment = exercise.Equipment,
                    DifficultyLevel = exercise.DifficultyLevel,
                    TrainingLocation = exercise.TrainingLocation,
                    Instructions = exercise.Instructions,
                    VideoUrl = exercise.VideoUrl,
                    ImageUrl = exercise.ImageUrl,
                    GifUrl = exercise.GifUrl,
                    EndImageUrl = exercise.EndImageUrl,
                    IsActive = exercise.IsActive,
                    ReviewStatus = exercise.ReviewStatus
                }), cancellationToken);
            var byId = details.ToDictionary(exercise => exercise.Id);
            foreach (var row in batch)
            {
                if (!byId.TryGetValue(row.Id, out var exercise)) continue;
                exercise.IsFavourite = row.IsFavourite;
                exercises.Add(exercise);
            }
        }

        if (totalPages is int pages)
        {
            var currentPage = page ?? 1;
            return ExerciseCatalogResult.Ok(new AdminCatalogPage<ExerciseResponse>(currentPage, currentPage < pages, exercises)
                { TotalPages = pages });
        }
        return ExerciseCatalogResult.Ok(exercises);
    }

    public async Task<ExerciseCatalogResult> GetAsync(
        Guid id,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var favourites = store.Favourites.Where(item => item.UserId == userId);

        var exercise = await store.FirstAsync(ForMember(userId).Where(x => x.Id == id)
            .Select(x => new ExerciseResponse
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                Description = x.Description,
                MuscleGroup = x.MuscleGroup,
                ExerciseType = x.ExerciseType,
                TrackingMode = x.TrackingMode,
                ExerciseSubcategory = x.ExerciseSubcategory,
                PrimaryMuscles = x.PrimaryMuscles,
                SecondaryMuscles = x.SecondaryMuscles,
                MovementPattern = x.MovementPattern,
                DefaultSets = x.DefaultSets,
                DefaultReps = x.DefaultReps,
                DefaultDurationMinutes = x.DefaultDurationMinutes,
                DefaultRestSeconds = x.DefaultRestSeconds,
                MetValue = x.MetValue,
                Equipment = x.Equipment,
                DifficultyLevel = x.DifficultyLevel,
                TrainingLocation = x.TrainingLocation,
                Instructions = x.Instructions,
                VideoUrl = x.VideoUrl,
                ImageUrl = x.ImageUrl,
                GifUrl = x.GifUrl,
                EndImageUrl = x.EndImageUrl,
                IsFavourite = favourites.Any(item => item.ExerciseId == x.Id),
                IsActive = x.IsActive,
                ReviewStatus = x.ReviewStatus
            }), cancellationToken);

        if (exercise is null)
        {
            return ExerciseCatalogResult.NotFound();
        }

        return ExerciseCatalogResult.Ok(exercise);
    }

    public async Task<ExerciseCatalogResult> AddFavouriteAsync(Guid id, Guid? memberId, CancellationToken cancellationToken)
    {
        if (memberId is not Guid userId) return ExerciseCatalogResult.Unauthorized();

        if (!await store.AnyAsync(ForMember(userId), exercise => exercise.Id == id, cancellationToken))
        {
            return ExerciseCatalogResult.NotFound();
        }

        if (!await store.AnyAsync(store.Favourites, item => item.UserId == userId && item.ExerciseId == id, cancellationToken))
        {
            store.AddFavourite(new ExerciseFavourite { UserId = userId, ExerciseId = id });
            await store.SaveChangesAsync(cancellationToken);
        }

        return ExerciseCatalogResult.NoContent();
    }

    public async Task<ExerciseCatalogResult> RemoveFavouriteAsync(Guid id, Guid? memberId, CancellationToken cancellationToken)
    {
        if (memberId is not Guid userId) return ExerciseCatalogResult.Unauthorized();

        await store.RemoveFavouriteAsync(userId, id, cancellationToken);
        return ExerciseCatalogResult.NoContent();
    }
}

public enum ExerciseAvailability
{
    Missing,
    Unavailable,
    Available
}
