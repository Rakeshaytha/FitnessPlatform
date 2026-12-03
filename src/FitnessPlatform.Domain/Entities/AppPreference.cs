namespace FitnessPlatform.Domain.Entities;

public sealed class AppPreference
{
    public string Category { get; set; } = "";
    public Guid OwnerId { get; set; }
    public string Value { get; set; } = "";
}
