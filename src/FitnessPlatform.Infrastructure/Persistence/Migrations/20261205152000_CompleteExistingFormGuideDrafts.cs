using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261205152000_CompleteExistingFormGuideDrafts")]
public sealed class CompleteExistingFormGuideDrafts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            UPDATE [Exercises]
            SET [PrimaryMuscles] = COALESCE(NULLIF([PrimaryMuscles], N''), reference.[Primary]),
                [SecondaryMuscles] = COALESCE(NULLIF([SecondaryMuscles], N''), reference.[Supporting]),
                [ImageUrl] = reference.[StartPhoto],
                [EndImageUrl] = reference.[EndPhoto]
            FROM [Exercises] AS exercise
            INNER JOIN (VALUES
                (N'Barbell Bench Press', N'Pectoralis major', N'Front deltoids, Triceps',
                 N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Bench_Press_-_Medium_Grip/0.jpg',
                 N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Bench_Press_-_Medium_Grip/1.jpg'),
                (N'Barbell Back Squat', N'Quadriceps, Glutes', N'Core, Hamstrings, Calves',
                 N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Squat/0.jpg',
                 N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Barbell_Squat/1.jpg')
            ) AS reference([Name], [Primary], [Supporting], [StartPhoto], [EndPhoto]) ON exercise.[Name] = reference.[Name]
            WHERE exercise.[ReviewStatus] = N'Draft' AND exercise.[OwnerUserId] IS NULL
                AND NULLIF(exercise.[ImageUrl], N'') IS NULL AND NULLIF(exercise.[EndImageUrl], N'') IS NULL;
            """);

    // Preserve reviewer edits and published media if this data enrichment is rolled back.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
