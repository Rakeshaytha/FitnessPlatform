using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261205151000_SeedExerciseFormGuideDrafts")]
public sealed class SeedExerciseFormGuideDrafts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        // The two pose photographs come from the Unlicense-marked yuhonas/free-exercise-db.
        migrationBuilder.Sql("""
            INSERT INTO [Exercises] ([Id], [Code], [Name], [Description], [MuscleGroup], [Equipment],
                [DifficultyLevel], [TrainingLocation], [ExerciseType], [Instructions], [PrimaryMuscles],
                [SecondaryMuscles], [ImageUrl], [EndImageUrl], [IsActive], [ReviewStatus], [CreatedAtUtc], [UpdatedAtUtc])
            SELECT '6f381a6a-19de-4386-0001-000000000101', N'REPPATH-FORM-BENCH', N'Barbell Bench Press',
                N'A flat-bench barbell press for the chest, with support from the shoulders and triceps.',
                N'Chest', N'Barbell, Bench', N'Intermediate', N'Gym', N'Strength',
                N'1. Lie on a flat bench with your feet planted and the bar over your chest. 2. Lower the bar under control toward your chest. 3. Press it back up and rerack it after the set.',
                N'Pectoralis major', N'Front deltoids, Triceps',
                N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Bench_Press_-_Medium_Grip/0.jpg',
                N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Bench_Press_-_Medium_Grip/1.jpg',
                1, N'Draft', SYSUTCDATETIME(), SYSUTCDATETIME()
            WHERE NOT EXISTS (SELECT 1 FROM [Exercises] WHERE [Name] = N'Barbell Bench Press');

            INSERT INTO [Exercises] ([Id], [Code], [Name], [Description], [MuscleGroup], [Equipment],
                [DifficultyLevel], [TrainingLocation], [ExerciseType], [Instructions], [PrimaryMuscles],
                [SecondaryMuscles], [ImageUrl], [EndImageUrl], [IsActive], [ReviewStatus], [CreatedAtUtc], [UpdatedAtUtc])
            SELECT '6f381a6a-19de-4386-0001-000000000102', N'REPPATH-FORM-SQUAT', N'Barbell Back Squat',
                N'A loaded squat that targets the thighs and glutes and challenges trunk stability.',
                N'Quadriceps', N'Barbell', N'Intermediate', N'Gym', N'Strength',
                N'1. Position the bar across your upper back and brace your trunk. 2. Bend your knees and hips and lower under control. 3. Push through your feet to return to standing.',
                N'Quadriceps, Glutes', N'Core, Hamstrings, Calves',
                N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Squat/0.jpg',
                N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Squat/1.jpg',
                1, N'Draft', SYSUTCDATETIME(), SYSUTCDATETIME()
            WHERE NOT EXISTS (SELECT 1 FROM [Exercises] WHERE [Name] = N'Barbell Back Squat');
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DELETE FROM [Exercises]
            WHERE [ReviewStatus] = N'Draft' AND [Id] IN
                ('6f381a6a-19de-4386-0001-000000000101', '6f381a6a-19de-4386-0001-000000000102');
            """);
}
