namespace FitnessPlatform.Contracts;

public sealed record MasterOptionResponse(string Category, string Code, string Value, int SortOrder, bool IsActive);

public sealed record SaveMasterOptionRequest(string Value, int SortOrder, bool IsActive);
