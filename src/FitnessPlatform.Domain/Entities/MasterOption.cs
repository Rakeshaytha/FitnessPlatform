namespace FitnessPlatform.Domain.Entities;

public sealed class MasterOption
{
    public string Category { get; set; } = "";
    public string Code { get; set; } = "";
    public string Value { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
