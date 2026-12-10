using FitnessPlatform.Contracts.MemberWorkoutPlanAssignments;
using FitnessPlatform.Contracts.WorkoutPlans;
using FitnessPlatform.Domain.Entities;

namespace FitnessPlatform.Application.WorkoutPlans;

public static class MemberTrainingPlanMapper
{
    public static MemberWorkoutPlanDetailResponse
        MapMemberWorkoutPlanDetailResponse(
            MemberWorkoutPlanAssignment assignment,
            IEnumerable<WorkoutPlanDay> workoutDays)
    {
        return new MemberWorkoutPlanDetailResponse
        {
            Assignment = MapMemberAssignmentResponse(assignment),
            NutritionGoal = assignment.WorkoutPlan.NutritionGoal,
            MealPlanName = assignment.WorkoutPlan.MealPlanName,
            MealSchedule = assignment.WorkoutPlan.MealSchedule,
            DietType = assignment.WorkoutPlan.DietType,
            Cuisine = assignment.WorkoutPlan.Cuisine,

            Days = workoutDays
                .OrderBy(x => x.DayNumber)
                .ThenBy(x => x.Id)
                .Select(MapWorkoutDayDetailResponse)
                .ToList()
        };
    }

    public static WorkoutPlanDayDetailResponse
        MapWorkoutDayDetailResponse(
            WorkoutPlanDay day)
    {
        return new WorkoutPlanDayDetailResponse
        {
            Id = day.Id,
            WorkoutPlanId = day.WorkoutPlanId,
            DayNumber = day.DayNumber,
            Name = day.Name,
            Description = day.Description,
            IsRestDay = day.IsRestDay,
            AllowFreestyle = day.AllowFreestyle,
            EstimatedDurationMinutes = day.EstimatedDurationMinutes,

            Exercises = day.Exercises
                .OrderBy(x => x.ExerciseOrder)
                .ThenBy(x => x.Id)
                .Select(MapWorkoutExerciseDetailResponse)
                .ToList()
        };
    }

    public static WorkoutPlanExerciseDetailResponse
        MapWorkoutExerciseDetailResponse(
            WorkoutPlanExercise exercise)
    {
        return new WorkoutPlanExerciseDetailResponse
        {
            Id = exercise.Id,
            WorkoutPlanDayId = exercise.WorkoutPlanDayId,
            ExerciseId = exercise.ExerciseId,
            ExerciseCode = exercise.Exercise.Code,
            ExerciseName = exercise.Exercise.Name,
            TrackingMode = exercise.Exercise.TrackingMode,
            Equipment = exercise.Exercise.Equipment,
            ExerciseType = exercise.Exercise.ExerciseType,
            ExerciseOrder = exercise.ExerciseOrder,
            Sets = exercise.Sets,
            Reps = exercise.Reps,
            RestSeconds = exercise.RestSeconds,
            DurationSeconds = exercise.DurationSeconds,
            Notes = exercise.Notes
        };
    }

    public static MemberActiveWorkoutPlanResponse
        MapMemberAssignmentResponse(
            MemberWorkoutPlanAssignment assignment)
    {
        return new MemberActiveWorkoutPlanResponse
        {
            Id = assignment.Id,
            UserProfileId = assignment.UserProfileId,
            WorkoutPlanId = assignment.WorkoutPlanId,
            WorkoutPlanName = assignment.WorkoutPlan.Name,
            Description = assignment.WorkoutPlan.Description,
            GoalCode = assignment.WorkoutPlan.GoalCode,
            ExperienceLevel = assignment.WorkoutPlan.ExperienceLevel,
            TrainingLocation = assignment.WorkoutPlan.TrainingLocation,
            DaysPerWeek = assignment.WorkoutPlan.DaysPerWeek,
            DurationWeeks = assignment.WorkoutPlan.DurationWeeks,
            VersionNumber = assignment.WorkoutPlan.VersionNumber,
            VersionGroupId = assignment.WorkoutPlan.VersionGroupId,
            IsLatestVersion = assignment.WorkoutPlan.IsLatestVersion,
            Status = assignment.Status,
            StartDate = assignment.StartDate,
            EndDate = assignment.EndDate,
            AssignedAtUtc = assignment.AssignedAtUtc
        };
    }

    public static MemberWorkoutPlanAssignmentResponse
        MapAssignmentResponse(
            MemberWorkoutPlanAssignment assignment)
    {
        return new MemberWorkoutPlanAssignmentResponse
        {
            Id = assignment.Id,

            UserProfileId = assignment.UserProfileId,

            WorkoutPlanId = assignment.WorkoutPlanId,

            WorkoutPlanName = assignment.WorkoutPlan.Name,

            GoalCode = assignment.WorkoutPlan.GoalCode,

            ExperienceLevel =
                assignment.WorkoutPlan.ExperienceLevel,

            TrainingLocation =
                assignment.WorkoutPlan.TrainingLocation,

            DaysPerWeek =
                assignment.WorkoutPlan.DaysPerWeek,

            DurationWeeks =
                assignment.WorkoutPlan.DurationWeeks,

            VersionNumber =
                assignment.WorkoutPlan.VersionNumber,

            VersionGroupId =
                assignment.WorkoutPlan.VersionGroupId,

            IsLatestVersion =
                assignment.WorkoutPlan.IsLatestVersion,

            Status = assignment.Status,

            StartDate = assignment.StartDate,

            EndDate = assignment.EndDate,

            AssignedAtUtc = assignment.AssignedAtUtc,

            AssignedByUserId = assignment.AssignedByUserId,

            Notes = assignment.Notes,

            DeactivatedAtUtc = assignment.DeactivatedAtUtc,

            CreatedAtUtc = assignment.CreatedAtUtc,

            UpdatedAtUtc = assignment.UpdatedAtUtc
        };
    }
}
