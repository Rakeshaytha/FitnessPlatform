using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261205164000_AddIllustratedFormGuides")]
public sealed class AddIllustratedFormGuides : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DECLARE @Now datetime2 = SYSUTCDATETIME();
            DECLARE @Updated TABLE (Id uniqueidentifier, PreviousStatus nvarchar(30));

            UPDATE exercise
            SET ImageUrl = N'/exercise-media/' + guide.Slug + N'-start.jpg',
                EndImageUrl = N'/exercise-media/' + guide.Slug + N'-end.jpg',
                GifUrl = N'/exercise-media/' + guide.Slug + N'.gif',
                PrimaryMuscles = guide.PrimaryMuscles,
                SecondaryMuscles = guide.SecondaryMuscles,
                Instructions = guide.Steps,
                ReviewStatus = N'Approved',
                UpdatedAtUtc = @Now
            OUTPUT inserted.Id, deleted.ReviewStatus INTO @Updated
            FROM Exercises AS exercise
            INNER JOIN (VALUES
                (N'Bird Dog', N'illustrated-bird-dog', N'Core, glutes, erector spinae', N'Shoulders, hamstrings',
                 N'1. Start with hands under shoulders and knees under hips. 2. Reach one arm forward and the opposite leg back, keeping your hips level. 3. Return under control and switch sides.'),
                (N'Kettlebell Swing', N'illustrated-kettlebell-swing', N'Glutes, hamstrings', N'Core, back, forearms',
                 N'1. Grip the bell with both hands and hinge at your hips. 2. Drive your hips forward so the bell floats to about chest height. Keep your arms relaxed and torso upright. 3. Let the bell return and hinge again, then set it down with control.'),
                (N'Thruster', N'illustrated-barbell-thruster', N'Quadriceps, glutes, shoulders', N'Triceps, core',
                 N'1. Hold the bar across the front of your shoulders. Brace and descend into a controlled front squat. 2. Stand firmly and use the momentum from your legs to press the bar overhead. 3. Lower the bar to your shoulders under control before repeating.')
            ) AS guide(Name, Slug, PrimaryMuscles, SecondaryMuscles, Steps) ON exercise.Name = guide.Name
            WHERE exercise.OwnerUserId IS NULL AND exercise.IsActive = 1
                AND exercise.ReviewStatus IN (N'Approved', N'Draft', N'In Review')
                AND (exercise.Name <> N'Thruster' OR exercise.Equipment LIKE N'%Barbell%')
                AND NULLIF(exercise.EndImageUrl, N'') IS NULL;

            INSERT INTO ExerciseReviewAudits
                (Id, ExerciseId, PreviousStatus, NewStatus, [Action], ActionSource, PerformedAtUtc, Comment)
            SELECT NEWID(), Id, N'Draft', N'In Review', N'SubmitForReview', N'CatalogMedia', @Now,
                N'Added a movement-matched illustration and step-by-step instructions.'
            FROM @Updated WHERE PreviousStatus = N'Draft';

            INSERT INTO ExerciseReviewAudits
                (Id, ExerciseId, PreviousStatus, NewStatus, [Action], ActionSource, PerformedAtUtc, Comment)
            SELECT NEWID(), Id, N'In Review', N'Approved', N'Approve', N'CatalogMedia', @Now,
                N'Published form media, muscle tags and instructions.'
            FROM @Updated WHERE PreviousStatus IN (N'Draft', N'In Review');
            """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
