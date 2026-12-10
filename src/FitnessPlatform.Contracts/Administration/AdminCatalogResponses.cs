namespace FitnessPlatform.Contracts.Administration;

public sealed record AdminCatalogPage<T>(int Page, bool HasNextPage, List<T> Items)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? TotalPages { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? TotalRecords { get; init; }
}

public sealed record AdminWorkoutPlanListItem(
    Guid Id, string Name, string GoalCode, string ReviewStatus, bool IsActive, bool IsLatestVersion, int VersionNumber);

public sealed record AdminMemberListItem(Guid ProfileId, string FirstName, string LastName, string Email);
