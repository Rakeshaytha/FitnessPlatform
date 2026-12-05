using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FitnessPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FitnessPlatformDbContext))]
[Migration("20261205162000_CompleteHipSwitchGuides")]
public sealed class CompleteHipSwitchGuides : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DECLARE @Steps nvarchar(2000) =
                N'1. Sit tall with both knees bent and feet down. Rest your hands lightly behind you for balance.' + NCHAR(10) +
                N'2. Turn both knees toward one side. The front and back legs each form roughly a right angle. Use a comfortable range.' + NCHAR(10) +
                N'3. Lift your knees through the center, then turn to the other side. Move slowly and breathe steadily.';

            UPDATE [Exercises]
            SET [ImageUrl] = N'/exercise-media/hip-switch-start.jpg',
                [EndImageUrl] = N'/exercise-media/hip-switch-end.jpg',
                [GifUrl] = N'/exercise-media/hip-switch.gif',
                [PrimaryMuscles] = N'Hip rotators, Glutes',
                [SecondaryMuscles] = N'Adductors, Core',
                [Instructions] = @Steps + CASE
                    WHEN [Name] LIKE N'%(AMRAP Interval)' THEN NCHAR(10) + N'Alternate for the assigned interval while each switch stays smooth.'
                    WHEN [Name] LIKE N'%(EMOM Style)' THEN NCHAR(10) + N'Each minute, do the assigned switches steadily and rest for the time remaining.'
                    WHEN [Name] LIKE N'%(Endurance High-Rep / Long-Duration)' THEN NCHAR(10) + N'Use a comfortable range and an even pace.'
                    WHEN [Name] LIKE N'%(Isometric Hold)' THEN NCHAR(10) + N'Hold each side for the assigned time and keep breathing.'
                    WHEN [Name] LIKE N'%(Pause)' THEN NCHAR(10) + N'Pause briefly on each side before switching.'
                    WHEN [Name] LIKE N'%(Recovery / Low-Intensity)' THEN NCHAR(10) + N'Use hand support and keep the movement easy.'
                    WHEN [Name] LIKE N'%(Tempo (3-1-1))' THEN NCHAR(10) + N'Lower for three seconds, pause for one second, and return through the center under control.'
                    ELSE N'' END,
                [UpdatedAtUtc] = SYSUTCDATETIME()
            WHERE [OwnerUserId] IS NULL AND [Name] IN (
                N'90/90 Hip Switch', N'90/90 Hip Switch (AMRAP Interval)', N'90/90 Hip Switch (EMOM Style)',
                N'90/90 Hip Switch (Endurance High-Rep / Long-Duration)', N'90/90 Hip Switch (Isometric Hold)',
                N'90/90 Hip Switch (Pause)', N'90/90 Hip Switch (Recovery / Low-Intensity)', N'90/90 Hip Switch (Tempo (3-1-1))')
                AND NULLIF([GifUrl], N'') IS NULL;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
