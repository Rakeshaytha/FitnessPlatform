namespace FitnessPlatform.Contracts;

public sealed record MasterImportBatch<T>(string Source, IReadOnlyList<MasterImportItem<T>> Items);
public sealed record MasterImportItem<T>(string ExternalId, T Value);
public sealed record MasterImportResult(int Added, int Existing);
