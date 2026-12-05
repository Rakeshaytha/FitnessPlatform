namespace FitnessPlatform.Contracts.Exercises;

public static class ExerciseMuscleMap
{
    public const string PrimaryColor = "#C6F432";
    public const string SupportingColor = "#38BDF8";
    public const string NeutralColor = "#485464";

    public readonly record struct Point(int X, int Y);
    public sealed record Region(string Group, Point[] Points);

    private static Region Shape(string group, params Point[] points) => new(group, points);
    private static IEnumerable<Region> Pair(string group, params Point[] left)
    {
        yield return Shape(group, left);
        yield return Shape(group, left.Select(point => new Point(100 - point.X, point.Y)).ToArray());
    }

    private static readonly Region Neck = Shape("", new(43, 20), new(57, 20), new(60, 27), new(67, 29),
        new(50, 35), new(33, 29), new(40, 27));
    private static readonly Region[] LowerLegs =
    [
        ..Pair("calves", new(31, 108), new(45, 107), new(44, 119), new(41, 132), new(37, 139), new(32, 136), new(30, 120)),
        ..Pair("", new(32, 133), new(40, 134), new(40, 140), new(35, 144), new(26, 144), new(25, 141)),
        ..Pair("forearms", new(17, 60), new(26, 62), new(24, 72), new(19, 82), new(14, 84), new(13, 77)),
        ..Pair("", new(14, 80), new(20, 82), new(19, 89), new(14, 93), new(10, 89), new(11, 84))
    ];

    public static IReadOnlyList<Region> Front { get; } =
    [
        Neck,
        ..Pair("chest", new(31, 27), new(43, 28), new(49, 32), new(49, 45), new(40, 46), new(31, 42), new(27, 35)),
        ..Pair("shoulders", new(31, 27), new(28, 33), new(28, 42), new(22, 47), new(17, 42), new(18, 35), new(24, 29)),
        ..Pair("biceps", new(23, 43), new(28, 45), new(28, 55), new(25, 65), new(19, 63), new(16, 57), new(18, 48)),
        ..Pair("core", new(31, 42), new(40, 46), new(50, 45), new(50, 72), new(44, 76), new(36, 69), new(33, 59)),
        ..Pair("hip rotators", new(35, 65), new(43, 72), new(44, 78), new(30, 85), new(28, 79), new(30, 71)),
        ..Pair("quadriceps", new(30, 79), new(43, 75), new(43, 91), new(45, 105), new(40, 112), new(33, 109), new(28, 99), new(27, 88)),
        ..Pair("adductors", new(42, 75), new(50, 76), new(49, 88), new(46, 104), new(43, 99), new(40, 86)),
        ..LowerLegs
    ];

    public static IReadOnlyList<Region> Back { get; } =
    [
        Neck,
        ..Pair("back", new(30, 28), new(43, 29), new(50, 34), new(50, 69), new(37, 71), new(34, 62), new(29, 50), new(26, 40)),
        ..Pair("shoulders", new(31, 28), new(29, 35), new(28, 43), new(22, 47), new(17, 42), new(18, 35), new(24, 29)),
        ..Pair("triceps", new(23, 43), new(28, 45), new(28, 55), new(25, 65), new(19, 63), new(16, 57), new(18, 48)),
        ..Pair("glutes", new(34, 67), new(44, 65), new(50, 69), new(50, 79), new(46, 86), new(37, 87), new(29, 81), new(29, 75)),
        ..Pair("hip rotators", new(31, 70), new(38, 73), new(44, 78), new(39, 81), new(31, 79), new(28, 76)),
        ..Pair("hamstrings", new(29, 81), new(37, 86), new(46, 84), new(46, 97), new(44, 108), new(39, 112), new(32, 108), new(28, 97)),
        ..LowerLegs
    ];

    public static string[] Tags(string? value) => (value ?? "").Replace('_', ' ')
        .Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static string ColorFor(string region, IReadOnlyList<string> primary, IReadOnlyList<string> supporting) =>
        primary.Any(tag => Group(tag) == region) ? PrimaryColor :
        supporting.Any(tag => Group(tag) == region) ? SupportingColor : NeutralColor;

    private static string Group(string value) => value.ToLowerInvariant() switch
    {
        "abdominals" or "abs" or "obliques" or "abdominal muscles" or "rectus abdominis" or "transverse abdominis" => "core",
        "pectorals" or "pectoralis major" or "pectoralis major clavicular" or "upper pectoralis" or "pecs" => "chest",
        "front deltoids" or "anterior deltoids" or "rear deltoids" or "medial deltoids" or "deltoids" or "rotator cuff" => "shoulders",
        "upper back" or "lower back" or "middle back" or "lats" or "latissimus dorsi" or "traps" or "trapezius" or "rhomboids" or "erector spinae" or "thoracic spine" => "back",
        "gluteus maximus" or "gluteus medius" => "glutes",
        "quads" => "quadriceps",
        "gastrocnemius" or "soleus" => "calves",
        "biceps brachii" or "brachialis" => "biceps",
        "triceps brachii" or "anconeus" => "triceps",
        _ => value.ToLowerInvariant()
    };
}
