using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261205163000_ExpandExerciseGuideCoverage")]
public sealed class ExpandExerciseGuideCoverage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DECLARE @Published TABLE (Id uniqueidentifier, PreviousStatus nvarchar(30));
            DECLARE @Now datetime2 = SYSUTCDATETIME();

            UPDATE exercise
            SET ImageUrl = N'/exercise-media/' + guide.Slug + N'-start.jpg',
                EndImageUrl = N'/exercise-media/' + guide.Slug + N'-end.jpg',
                GifUrl = N'/exercise-media/' + guide.Slug + N'.gif',
                PrimaryMuscles = COALESCE(NULLIF(exercise.PrimaryMuscles, N''), guide.PrimaryMuscles),
                SecondaryMuscles = COALESCE(NULLIF(exercise.SecondaryMuscles, N''), guide.SecondaryMuscles),
                Instructions = CASE WHEN NULLIF(LTRIM(RTRIM(exercise.Instructions)), N'') IS NULL THEN guide.Steps ELSE exercise.Instructions END,
                ReviewStatus = N'Approved',
                UpdatedAtUtc = @Now
            OUTPUT inserted.Id, deleted.ReviewStatus INTO @Published
            FROM Exercises AS exercise
            INNER JOIN (VALUES
                (N'Dumbbell Floor Press', N'dumbbell-floor-press', N'Chest', N'Triceps, anterior deltoids', N'1. Lie on your back with knees bent, feet down and a dumbbell in each hand. 2. Lower until the backs of your upper arms touch the floor gently. 3. Press the dumbbells upward and lower with control.'),
                (N'Dumbbell Shoulder Press', N'dumbbell-shoulder-press', N'Deltoids', N'Triceps, core', N'1. Bring the dumbbells to shoulder height with wrists over elbows. 2. Press overhead while keeping your torso steady. 3. Return to shoulder height under control.'),
                (N'Test Dumbbell Shoulder Press', N'dumbbell-shoulder-press', N'Deltoids', N'Triceps, core', N'1. Start with dumbbells at shoulder height. 2. Press overhead without arching your lower back. 3. Lower the dumbbells slowly.'),
                (N'Elliptical Training', N'elliptical-trainer', N'Quadriceps, glutes, cardiovascular', N'Hamstrings, calves', N'1. Put both feet on the pedals and start at a low resistance. 2. Keep your heels supported and use a smooth stride. 3. Slow down gradually and stop before stepping off.'),
                (N'Incline Push-up', N'incline-push-up', N'Chest', N'Triceps, anterior deltoids, core', N'1. Place your hands on a stable raised surface and step back into a straight line. 2. Bend your elbows and lower your chest toward the surface. 3. Push back to the start while keeping the hips steady.'),
                (N'Slow Mountain Climber', N'mountain-climbers', N'Core, hip flexors', N'Anterior deltoids, quadriceps', N'1. Set up in a high plank with your hands beneath your shoulders. 2. Slowly bring one knee under your torso. 3. Return that foot before switching sides.'),
                (N'Test Bench Press', N'barbell-bench-press-medium-grip', N'Chest', N'Triceps, anterior deltoids', N'1. Set up on a flat bench with your feet planted and use safeties or a spotter. 2. Lower the bar under control toward your chest. 3. Press the bar back up.'),
                (N'Test Dumbbell Row', N'one-arm-dumbbell-row', N'Lats, rhomboids', N'Biceps, rear deltoids', N'1. Support yourself with a steady bench. 2. Draw the dumbbell toward your hip without rotating the torso. 3. Lower with control and repeat on the other side.'),
                (N'Test Goblet Squat', N'goblet-squat', N'Quadriceps, glutes', N'Core, adductors', N'1. Hold the dumbbell close to your chest. 2. Bend your hips and knees while keeping your feet grounded. 3. Stand up under control.'),
                (N'Test Dumbbell Romanian Deadlift', N'illustrated-dumbbell-romanian-deadlift', N'Hamstrings, glutes', N'Erector spinae, forearms', N'1. Hold the dumbbells in front of your thighs with soft knees. 2. Push your hips back and let the weights track close to your legs. 3. Stand by extending your hips when you reach a comfortable hamstring stretch.'),
                (N'Side Plank', N'illustrated-side-plank', N'Obliques', N'Glutes, shoulders', N'1. Lie on your side with your elbow under your shoulder and legs stacked. 2. Lift the hips until your body forms a straight line. 3. Breathe during the hold, then lower and switch sides.'),
                (N'Cat-Cow Mobilization', N'illustrated-cat-cow', N'Erector spinae, abdominals', N'Shoulders', N'1. Start on hands and knees with wrists under shoulders and knees under hips. 2. Exhale and gently round your back. 3. Inhale, let the chest move forward and gently extend the spine. Alternate smoothly.')
            ) AS guide(Name, Slug, PrimaryMuscles, SecondaryMuscles, Steps) ON exercise.Name = guide.Name
            WHERE exercise.OwnerUserId IS NULL AND exercise.IsActive = 1
                AND exercise.ReviewStatus IN (N'Approved', N'Draft', N'In Review')
                AND NULLIF(exercise.GifUrl, N'') IS NULL;

            -- Rep schemes can reuse the base movement guide. Changed mechanics require their own guide.
            UPDATE variant
            SET ImageUrl = base.ImageUrl, EndImageUrl = base.EndImageUrl, GifUrl = base.GifUrl,
                PrimaryMuscles = COALESCE(NULLIF(variant.PrimaryMuscles, N''), base.PrimaryMuscles),
                SecondaryMuscles = COALESCE(NULLIF(variant.SecondaryMuscles, N''), base.SecondaryMuscles),
                Instructions = CONCAT(base.Instructions, NCHAR(10), style.Cue),
                ReviewStatus = N'Approved', UpdatedAtUtc = @Now
            OUTPUT inserted.Id, deleted.ReviewStatus INTO @Published
            FROM Exercises AS variant
            INNER JOIN (VALUES
                (N' (AMRAP Interval)', N'Use the assigned interval. Keep each repetition controlled, and stop the set if your form changes.'),
                (N' (EMOM Style)', N'At the start of each minute, complete the assigned work. Rest for the rest of that minute.'),
                (N' (Endurance High-Rep / Long-Duration)', N'Choose a manageable load or pace and maintain the same movement throughout the set.'),
                (N' (Recovery / Low-Intensity)', N'Use an easy pace or lighter load and a range you can control.')
            ) AS style(Suffix, Cue) ON RIGHT(variant.Name, LEN(style.Suffix)) = style.Suffix
            CROSS APPLY (
                SELECT TOP (1) item.ImageUrl, item.EndImageUrl, item.GifUrl, item.PrimaryMuscles,
                    item.SecondaryMuscles, item.Instructions
                FROM Exercises AS item
                WHERE item.Name = LEFT(variant.Name, CASE WHEN LEN(variant.Name) > LEN(style.Suffix)
                    THEN LEN(variant.Name) - LEN(style.Suffix) ELSE 0 END)
                  AND item.OwnerUserId IS NULL AND item.IsActive = 1 AND item.ReviewStatus = N'Approved'
                  AND item.GifUrl LIKE N'/exercise-media/%'
                  AND NULLIF(item.EndImageUrl, N'') IS NOT NULL
                  AND NULLIF(item.Instructions, N'') IS NOT NULL
                  AND item.Name NOT IN (N'Power Clean', N'Box Jump', N'Burpee', N'Medicine Ball Slam', N'Battle Rope Alternating Waves', N'Turkish Get-Up')
                ORDER BY item.Id
            ) AS base
            WHERE variant.OwnerUserId IS NULL AND variant.IsActive = 1
                AND variant.ReviewStatus IN (N'Draft', N'In Review', N'Approved')
                AND NULLIF(variant.GifUrl, N'') IS NULL AND NULLIF(variant.Instructions, N'') IS NULL
                AND LEN(base.Instructions) + LEN(style.Cue) + 1 <= 4000;

            INSERT INTO ExerciseReviewAudits
                (Id, ExerciseId, PreviousStatus, NewStatus, [Action], ActionSource, PerformedAtUtc, Comment)
            SELECT NEWID(), Id, N'Draft', N'In Review', N'SubmitForReview', N'CatalogMedia', @Now,
                N'Added a movement-matched form guide and instructions.'
            FROM @Published WHERE PreviousStatus = N'Draft';

            INSERT INTO ExerciseReviewAudits
                (Id, ExerciseId, PreviousStatus, NewStatus, [Action], ActionSource, PerformedAtUtc, Comment)
            SELECT NEWID(), Id, N'In Review', N'Approved', N'Approve', N'CatalogMedia', @Now,
                N'Published form media, muscle tags and instructions.'
            FROM @Published WHERE PreviousStatus IN (N'Draft', N'In Review');
            """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
