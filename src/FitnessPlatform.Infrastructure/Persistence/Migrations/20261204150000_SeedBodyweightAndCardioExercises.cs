using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261204150000_SeedBodyweightAndCardioExercises")]
public sealed class SeedBodyweightAndCardioExercises : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        // Demonstration photos are from yuhonas/free-exercise-db (Unlicense).
        migrationBuilder.Sql("""
            -- Reactivate the same catalog identities if this migration was rolled back.
            UPDATE [Exercises]
            SET [IsActive] = 1, [UpdatedAtUtc] = SYSUTCDATETIME()
            WHERE [IsActive] = 0 AND [Id] IN (
                '6f381a6a-19de-4386-0001-000000000021',
                '6f381a6a-19de-4386-0001-000000000022',
                '6f381a6a-19de-4386-0001-000000000023',
                '6f381a6a-19de-4386-0001-000000000024',
                '6f381a6a-19de-4386-0001-000000000025',
                '6f381a6a-19de-4386-0001-000000000026',
                '6f381a6a-19de-4386-0001-000000000027',
                '6f381a6a-19de-4386-0001-000000000028'
            );

            INSERT INTO [Exercises] ([Id], [Code], [Name], [Description], [MuscleGroup], [Equipment],
                [DifficultyLevel], [TrainingLocation], [ExerciseType], [TrackingMode], [Instructions],
                [ImageUrl], [IsActive], [ReviewStatus], [CreatedAtUtc], [UpdatedAtUtc])
            SELECT seed.[Id], seed.[Code], seed.[Name], seed.[Instructions], seed.[MuscleGroup], seed.[Equipment],
                seed.[Difficulty], seed.[Location], seed.[Type], seed.[TrackingMode], seed.[Instructions],
                seed.[ImageUrl], 1, N'Approved', SYSUTCDATETIME(), SYSUTCDATETIME()
            FROM (VALUES
                ('6f381a6a-19de-4386-0001-000000000021', N'REPPATH-CATALOG-SIDE-PLANK', N'Side Plank', N'Stack your shoulders and hips, lift your hips, and hold. Repeat on the other side.', N'Abdominals', N'Bodyweight', N'Beginner', N'Mixed', N'Strength', N'Hold', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Side_Bridge/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000022', N'REPPATH-CATALOG-PUSH-UP', N'Push-up', N'Keep your body straight, lower your chest toward the floor, and press back up.', N'Chest', N'Bodyweight', N'Beginner', N'Mixed', N'Strength', N'Bodyweight', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Pushups/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000023', N'REPPATH-CATALOG-INCLINE-PUSH-UP', N'Incline Push-up', N'Place your hands on a stable bench, lower your chest toward it, and press back up.', N'Chest', N'Bench', N'Beginner', N'Mixed', N'Strength', N'Bodyweight', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Incline_Push-Up/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000024', N'REPPATH-CATALOG-TREADMILL-WALK', N'Treadmill Walking', N'Start at a comfortable speed and walk with an upright posture.', N'Quadriceps', N'Treadmill', N'Beginner', N'Gym', N'Cardio', N'Cardio', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Walking_Treadmill/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000025', N'REPPATH-CATALOG-TREADMILL-RUN', N'Treadmill Running', N'Begin at a walk and increase to a comfortable running pace.', N'Quadriceps', N'Treadmill', N'Beginner', N'Gym', N'Cardio', N'Cardio', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Running_Treadmill/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000026', N'REPPATH-CATALOG-STATIONARY-CYCLING', N'Stationary Cycling', N'Adjust the seat and pedal smoothly at a comfortable resistance.', N'Quadriceps', N'Stationary Bike', N'Beginner', N'Gym', N'Cardio', N'Cardio', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Bicycling_Stationary/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000027', N'REPPATH-CATALOG-ELLIPTICAL', N'Elliptical Training', N'Keep your feet on the pedals and move steadily with an upright posture.', N'Quadriceps', N'Elliptical', N'Beginner', N'Gym', N'Cardio', N'Cardio', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Elliptical_Trainer/1.jpg'),
                ('6f381a6a-19de-4386-0001-000000000028', N'REPPATH-CATALOG-INDOOR-ROWING', N'Indoor Rowing', N'Push with your legs, then draw the handle toward your lower ribs. Reverse that order on the return.', N'Back', N'Rowing Machine', N'Beginner', N'Gym', N'Cardio', N'Cardio', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Rowing_Stationary/1.jpg')
            ) AS seed ([Id], [Code], [Name], [Instructions], [MuscleGroup], [Equipment],
                [Difficulty], [Location], [Type], [TrackingMode], [ImageUrl])
            WHERE NOT EXISTS (
                SELECT 1 FROM [Exercises] AS existing
                WHERE existing.[Code] = seed.[Code] OR (existing.[Name] = seed.[Name]
                    AND existing.[IsActive] = 1 AND existing.[ReviewStatus] = N'Approved')
            );
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            UPDATE [Exercises]
            SET [IsActive] = 0, [UpdatedAtUtc] = SYSUTCDATETIME()
            WHERE [Id] IN (
                '6f381a6a-19de-4386-0001-000000000021',
                '6f381a6a-19de-4386-0001-000000000022',
                '6f381a6a-19de-4386-0001-000000000023',
                '6f381a6a-19de-4386-0001-000000000024',
                '6f381a6a-19de-4386-0001-000000000025',
                '6f381a6a-19de-4386-0001-000000000026',
                '6f381a6a-19de-4386-0001-000000000027',
                '6f381a6a-19de-4386-0001-000000000028'
            );
            """);
}
