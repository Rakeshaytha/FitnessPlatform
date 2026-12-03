using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261202133000_SeedPopularTrainingPlans")]
public sealed class SeedPopularTrainingPlans : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            INSERT INTO [WorkoutPlans] ([Id], [Name], [Description], [GoalCode], [ExperienceLevel], [TrainingLocation],
                [DaysPerWeek], [DurationWeeks], [IsActive], [ReviewStatus], [VersionNumber], [VersionGroupId], [IsLatestVersion], [CreatedAtUtc], [UpdatedAtUtc]) VALUES
                ('6f381a6a-19de-4386-0002-000000000003', N'Endurance basics', N'Two sessions with controlled bodyweight intervals and core work.', N'GENERAL_FITNESS', N'Beginner', N'Home', 2, 4, 1, N'Approved', 1, '6f381a6a-19de-4386-0002-000000000003', 1, '2026-12-02T00:00:00', '2026-12-02T00:00:00'),
                ('6f381a6a-19de-4386-0002-000000000004', N'Powerlifting movement prep', N'Two lower-load gym sessions covering pressing and squatting patterns.', N'GENERAL_FITNESS', N'Beginner', N'Gym', 2, 4, 1, N'Approved', 1, '6f381a6a-19de-4386-0002-000000000004', 1, '2026-12-02T00:00:00', '2026-12-02T00:00:00');
            INSERT INTO [WorkoutPlanDays] ([Id], [WorkoutPlanId], [DayNumber], [Name], [Description], [IsRestDay], [EstimatedDurationMinutes]) VALUES
                ('6f381a6a-19de-4386-0003-000000000021', '6f381a6a-19de-4386-0002-000000000003', 1, N'Cardio intervals', N'', 0, 25),
                ('6f381a6a-19de-4386-0003-000000000022', '6f381a6a-19de-4386-0002-000000000003', 2, N'Cardio and core', N'', 0, 25),
                ('6f381a6a-19de-4386-0003-000000000031', '6f381a6a-19de-4386-0002-000000000004', 1, N'Squat and press patterns', N'', 0, 25),
                ('6f381a6a-19de-4386-0003-000000000032', '6f381a6a-19de-4386-0002-000000000004', 2, N'Squat and press practice', N'', 0, 25);
            INSERT INTO [WorkoutPlanExercises] ([Id], [WorkoutPlanDayId], [ExerciseId], [ExerciseOrder], [Sets], [Reps], [RestSeconds], [DurationSeconds], [Notes]) VALUES
                ('6f381a6a-19de-4386-0004-000000000300', '6f381a6a-19de-4386-0003-000000000021', '6f381a6a-19de-4386-0001-000000000013', 1, 2, 0, 60, 20, N''),
                ('6f381a6a-19de-4386-0004-000000000301', '6f381a6a-19de-4386-0003-000000000021', '6f381a6a-19de-4386-0001-000000000009', 2, 2, 0, 60, 15, N''),
                ('6f381a6a-19de-4386-0004-000000000302', '6f381a6a-19de-4386-0003-000000000022', '6f381a6a-19de-4386-0001-000000000013', 1, 2, 0, 60, 20, N''),
                ('6f381a6a-19de-4386-0004-000000000303', '6f381a6a-19de-4386-0003-000000000022', '6f381a6a-19de-4386-0001-000000000009', 2, 2, 0, 60, 20, N''),
                ('6f381a6a-19de-4386-0004-000000000304', '6f381a6a-19de-4386-0003-000000000031', '6f381a6a-19de-4386-0001-000000000007', 1, 2, 6, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000305', '6f381a6a-19de-4386-0003-000000000031', '6f381a6a-19de-4386-0001-000000000001', 2, 2, 6, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000306', '6f381a6a-19de-4386-0003-000000000032', '6f381a6a-19de-4386-0001-000000000007', 1, 2, 6, 60, NULL, N''),
                ('6f381a6a-19de-4386-0004-000000000307', '6f381a6a-19de-4386-0003-000000000032', '6f381a6a-19de-4386-0001-000000000001', 2, 2, 6, 60, NULL, N'');
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DELETE FROM [WorkoutPlanExercises] WHERE [Id] IN ('6f381a6a-19de-4386-0004-000000000300', '6f381a6a-19de-4386-0004-000000000301', '6f381a6a-19de-4386-0004-000000000302', '6f381a6a-19de-4386-0004-000000000303', '6f381a6a-19de-4386-0004-000000000304', '6f381a6a-19de-4386-0004-000000000305', '6f381a6a-19de-4386-0004-000000000306', '6f381a6a-19de-4386-0004-000000000307');
            DELETE FROM [WorkoutPlanDays] WHERE [Id] IN ('6f381a6a-19de-4386-0003-000000000021', '6f381a6a-19de-4386-0003-000000000022', '6f381a6a-19de-4386-0003-000000000031', '6f381a6a-19de-4386-0003-000000000032');
            DELETE FROM [WorkoutPlans] WHERE [Id] IN ('6f381a6a-19de-4386-0002-000000000003', '6f381a6a-19de-4386-0002-000000000004');
            """);
}
