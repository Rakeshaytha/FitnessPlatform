using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261204160000_SeedStrengthCoreAndCardioPlan")]
public sealed class SeedStrengthCoreAndCardioPlan : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @plan uniqueidentifier = '6f381a6a-19de-4386-0002-000000000005';
        DECLARE @day uniqueidentifier = '6f381a6a-19de-4386-0003-000000000041';

        IF EXISTS (SELECT 1 FROM [WorkoutPlans] WHERE [Id] = @plan)
        BEGIN
            UPDATE [WorkoutPlans] SET [IsActive] = 1, [UpdatedAtUtc] = SYSUTCDATETIME() WHERE [Id] = @plan;
            RETURN;
        END;

        INSERT INTO [WorkoutPlans] ([Id], [Name], [Description], [GoalCode], [ExperienceLevel],
            [TrainingLocation], [DaysPerWeek], [DurationWeeks], [IsActive], [ReviewStatus],
            [VersionNumber], [VersionGroupId], [IsLatestVersion], [CreatedAtUtc], [UpdatedAtUtc])
        VALUES (@plan, N'Gym strength, core and cardio', N'Practice weighted strength, bodyweight reps, a timed hold and an easy cardio finish.',
            N'GENERAL_FITNESS', N'Beginner', N'Gym', 1, 4, 1, N'Approved', 1, @plan, 1, SYSUTCDATETIME(), SYSUTCDATETIME());

        INSERT INTO [WorkoutPlanDays] ([Id], [WorkoutPlanId], [DayNumber], [Name], [Description], [IsRestDay], [EstimatedDurationMinutes])
        VALUES (@day, @plan, 1, N'Full-body practice', N'Choose a comfortable load and pace.', 0, 30);

        INSERT INTO [WorkoutPlanExercises] ([Id], [WorkoutPlanDayId], [ExerciseId], [ExerciseOrder],
            [Sets], [Reps], [RestSeconds], [DurationSeconds], [Notes])
        SELECT demo.[Id], @day, exercise.[Id], demo.[Order], demo.[Sets], demo.[Reps], demo.[Rest], demo.[Duration], N''
        FROM (VALUES
            ('6f381a6a-19de-4386-0004-000000000401', N'Dumbbell Squat', 1, 2, 8, 60, NULL),
            ('6f381a6a-19de-4386-0004-000000000402', N'Incline Push-up', 2, 2, 8, 45, NULL),
            ('6f381a6a-19de-4386-0004-000000000403', N'Side Plank', 3, 2, 0, 30, 20),
            ('6f381a6a-19de-4386-0004-000000000404', N'Elliptical Training', 4, 1, 0, 0, 480)
        ) AS demo ([Id], [Name], [Order], [Sets], [Reps], [Rest], [Duration])
        CROSS APPLY (
            SELECT TOP (1) [Id] FROM [Exercises]
            WHERE [Name] = demo.[Name] AND [IsActive] = 1 AND [ReviewStatus] = N'Approved' AND [OwnerUserId] IS NULL
            ORDER BY CASE WHEN [Code] LIKE N'REPPATH-%' THEN 0 ELSE 1 END, [Id]
        ) AS exercise;
        IF @@ROWCOUNT <> 4
            THROW 51000, 'The sample workout requires all four approved exercises.', 1;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        UPDATE [WorkoutPlans] SET [IsActive] = 0 WHERE [Id] = '6f381a6a-19de-4386-0002-000000000005';
        """);
}
