using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261201110000_SeedTrainingStarterCatalog")]
public sealed class SeedTrainingStarterCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Demonstration photos are from yuhonas/free-exercise-db, which uses the Unlicense.
        migrationBuilder.Sql("""
            INSERT INTO [Exercises] ([Id], [Code], [Name], [Description], [MuscleGroup], [Equipment],
                [DifficultyLevel], [TrainingLocation], [ExerciseType], [Instructions], [ImageUrl],
                [IsActive], [ReviewStatus], [CreatedAtUtc], [UpdatedAtUtc]) VALUES
                ('6f381a6a-19de-4386-0001-000000000001', N'REPPATH-STARTER-BENCH', N'Dumbbell Bench Press', N'Set your feet, lower the dumbbells under control, then press up.', N'Chest', N'Dumbbell, Bench', N'Beginner', N'Gym', N'Strength', N'Set your feet, lower the dumbbells under control, then press up.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Bench_Press/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000002', N'REPPATH-STARTER-FLY', N'Dumbbell Fly', N'Keep a soft bend in your elbows and bring the weights together above your chest.', N'Chest', N'Dumbbell, Bench', N'Beginner', N'Gym', N'Strength', N'Keep a soft bend in your elbows and bring the weights together above your chest.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Flyes/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000003', N'REPPATH-STARTER-PUSH', N'Cable Triceps Pushdown', N'Keep your elbows close to your sides and straighten your arms with control.', N'Triceps', N'Cable', N'Beginner', N'Gym', N'Strength', N'Keep your elbows close to your sides and straighten your arms with control.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Triceps_Pushdown/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000004', N'REPPATH-STARTER-LAT', N'Wide-Grip Lat Pulldown', N'Pull the bar toward your upper chest and control the return.', N'Lats', N'Cable', N'Beginner', N'Gym', N'Strength', N'Pull the bar toward your upper chest and control the return.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Wide-Grip_Lat_Pulldown/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000005', N'REPPATH-STARTER-ROW', N'One-Arm Dumbbell Row', N'Support your torso and bring your elbow back toward your hip.', N'Back', N'Dumbbell, Bench', N'Beginner', N'Gym', N'Strength', N'Support your torso and bring your elbow back toward your hip.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/One-Arm_Dumbbell_Row/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000006', N'REPPATH-STARTER-CURL', N'Dumbbell Biceps Curl', N'Keep your elbows still and lower each dumbbell slowly.', N'Biceps', N'Dumbbell', N'Beginner', N'Mixed', N'Strength', N'Keep your elbows still and lower each dumbbell slowly.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Bicep_Curl/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000007', N'REPPATH-STARTER-SQUAT', N'Dumbbell Squat', N'Keep your feet planted and bend your knees and hips together.', N'Quadriceps', N'Dumbbell', N'Beginner', N'Mixed', N'Strength', N'Keep your feet planted and bend your knees and hips together.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Squat/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000008', N'REPPATH-STARTER-LUNGE', N'Dumbbell Lunge', N'Take a comfortable step, lower with control, and return to standing.', N'Quadriceps', N'Dumbbell', N'Beginner', N'Mixed', N'Strength', N'Take a comfortable step, lower with control, and return to standing.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Lunges/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000009', N'REPPATH-STARTER-PLANK', N'Forearm Plank', N'Keep a straight line from shoulders to heels and breathe steadily.', N'Abdominals', N'Bodyweight', N'Beginner', N'Mixed', N'Strength', N'Keep a straight line from shoulders to heels and breathe steadily.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Plank/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000010', N'REPPATH-STARTER-SHOULDER', N'Dumbbell Shoulder Press', N'Press above your shoulders without arching your lower back.', N'Shoulders', N'Dumbbell, Bench', N'Beginner', N'Gym', N'Strength', N'Press above your shoulders without arching your lower back.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Shoulder_Press/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000011', N'REPPATH-STARTER-RAISE', N'Dumbbell Lateral Raise', N'Raise the dumbbells out to the sides with a slight elbow bend.', N'Shoulders', N'Dumbbell', N'Beginner', N'Mixed', N'Strength', N'Raise the dumbbells out to the sides with a slight elbow bend.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Side_Lateral_Raise/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000012', N'REPPATH-STARTER-FLOOR', N'Dumbbell Floor Press', N'Lie on the floor and lower until the upper arms touch lightly, then press.', N'Chest', N'Dumbbell', N'Beginner', N'Home', N'Strength', N'Lie on the floor and lower until the upper arms touch lightly, then press.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Dumbbell_Floor_Press/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0001-000000000013', N'REPPATH-STARTER-CLIMBER', N'Slow Mountain Climber', N'From a high plank, step one knee forward at a time at a controlled pace.', N'Abdominals', N'Bodyweight', N'Beginner', N'Home', N'Cardio', N'From a high plank, step one knee forward at a time at a controlled pace.', N'https://raw.githubusercontent.com/yuhonas/free-exercise-db/main/exercises/Mountain_Climbers/0.jpg', 1, N'Approved', '2026-12-01T00:00:00', '2026-12-01T00:00:00');

            INSERT INTO [WorkoutPlans] ([Id], [Name], [Description], [GoalCode], [ExperienceLevel], [TrainingLocation],
                [DaysPerWeek], [DurationWeeks], [IsActive], [ReviewStatus], [VersionNumber], [VersionGroupId], [IsLatestVersion], [CreatedAtUtc], [UpdatedAtUtc]) VALUES
                ('6f381a6a-19de-4386-0002-000000000001', N'4-day gym body-part split', N'Four gym sessions with separate chest and triceps, back and biceps, legs and core, and shoulders and arms days. Requires dumbbells, a bench, and cable equipment.', N'GENERAL_FITNESS', N'Beginner', N'Gym', 4, 4, 1, N'Approved', 1, '6f381a6a-19de-4386-0002-000000000001', 1, '2026-12-01T00:00:00', '2026-12-01T00:00:00'),
                ('6f381a6a-19de-4386-0002-000000000002', N'Home dumbbells + cardio', N'Three home sessions with light dumbbells and bodyweight. Includes controlled cardio intervals and requires no bench or cardio machine.', N'GENERAL_FITNESS', N'Beginner', N'Home', 3, 4, 1, N'Approved', 1, '6f381a6a-19de-4386-0002-000000000002', 1, '2026-12-01T00:00:00', '2026-12-01T00:00:00');

            INSERT INTO [WorkoutPlanDays] ([Id], [WorkoutPlanId], [DayNumber], [Name], [Description], [IsRestDay], [EstimatedDurationMinutes]) VALUES
                ('6f381a6a-19de-4386-0003-000000000001', '6f381a6a-19de-4386-0002-000000000001', 1, N'Chest and triceps', N'', 0, 40),
                ('6f381a6a-19de-4386-0003-000000000002', '6f381a6a-19de-4386-0002-000000000001', 2, N'Back and biceps', N'', 0, 40),
                ('6f381a6a-19de-4386-0003-000000000003', '6f381a6a-19de-4386-0002-000000000001', 3, N'Legs and core', N'', 0, 40),
                ('6f381a6a-19de-4386-0003-000000000004', '6f381a6a-19de-4386-0002-000000000001', 4, N'Shoulders and arms', N'', 0, 40),
                ('6f381a6a-19de-4386-0003-000000000011', '6f381a6a-19de-4386-0002-000000000002', 1, N'Lower body and cardio', N'', 0, 25),
                ('6f381a6a-19de-4386-0003-000000000012', '6f381a6a-19de-4386-0002-000000000002', 2, N'Upper body and core', N'', 0, 25),
                ('6f381a6a-19de-4386-0003-000000000013', '6f381a6a-19de-4386-0002-000000000002', 3, N'Full body circuit', N'', 0, 25);

            INSERT INTO [WorkoutPlanExercises] ([Id], [WorkoutPlanDayId], [ExerciseId], [ExerciseOrder], [Sets], [Reps], [RestSeconds], [DurationSeconds], [Notes]) VALUES
                ('6f381a6a-19de-4386-0004-000000000001', '6f381a6a-19de-4386-0003-000000000001', '6f381a6a-19de-4386-0001-000000000001', 1, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000002', '6f381a6a-19de-4386-0003-000000000001', '6f381a6a-19de-4386-0001-000000000002', 2, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000003', '6f381a6a-19de-4386-0003-000000000001', '6f381a6a-19de-4386-0001-000000000003', 3, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000011', '6f381a6a-19de-4386-0003-000000000002', '6f381a6a-19de-4386-0001-000000000004', 1, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000012', '6f381a6a-19de-4386-0003-000000000002', '6f381a6a-19de-4386-0001-000000000005', 2, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000013', '6f381a6a-19de-4386-0003-000000000002', '6f381a6a-19de-4386-0001-000000000006', 3, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000021', '6f381a6a-19de-4386-0003-000000000003', '6f381a6a-19de-4386-0001-000000000007', 1, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000022', '6f381a6a-19de-4386-0003-000000000003', '6f381a6a-19de-4386-0001-000000000008', 2, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000023', '6f381a6a-19de-4386-0003-000000000003', '6f381a6a-19de-4386-0001-000000000009', 3, 3, 0, 60, 25, N''),
                ('6f381a6a-19de-4386-0004-000000000031', '6f381a6a-19de-4386-0003-000000000004', '6f381a6a-19de-4386-0001-000000000010', 1, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000032', '6f381a6a-19de-4386-0003-000000000004', '6f381a6a-19de-4386-0001-000000000011', 2, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000033', '6f381a6a-19de-4386-0003-000000000004', '6f381a6a-19de-4386-0001-000000000006', 3, 3, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000101', '6f381a6a-19de-4386-0003-000000000011', '6f381a6a-19de-4386-0001-000000000007', 1, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000102', '6f381a6a-19de-4386-0003-000000000011', '6f381a6a-19de-4386-0001-000000000008', 2, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000103', '6f381a6a-19de-4386-0003-000000000011', '6f381a6a-19de-4386-0001-000000000013', 3, 2, 0, 60, 20, N''),
                ('6f381a6a-19de-4386-0004-000000000111', '6f381a6a-19de-4386-0003-000000000012', '6f381a6a-19de-4386-0001-000000000012', 1, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000112', '6f381a6a-19de-4386-0003-000000000012', '6f381a6a-19de-4386-0001-000000000006', 2, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000113', '6f381a6a-19de-4386-0003-000000000012', '6f381a6a-19de-4386-0001-000000000009', 3, 2, 0, 60, 25, N''),
                ('6f381a6a-19de-4386-0004-000000000121', '6f381a6a-19de-4386-0003-000000000013', '6f381a6a-19de-4386-0001-000000000007', 1, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000122', '6f381a6a-19de-4386-0003-000000000013', '6f381a6a-19de-4386-0001-000000000012', 2, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000123', '6f381a6a-19de-4386-0003-000000000013', '6f381a6a-19de-4386-0001-000000000011', 3, 2, 10, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000124', '6f381a6a-19de-4386-0003-000000000013', '6f381a6a-19de-4386-0001-000000000013', 4, 2, 0, 60, 20, N'');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep seeded plan and exercise IDs because member plans and workout logs can reference them.
    }
}
