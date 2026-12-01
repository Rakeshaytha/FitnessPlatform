using System.Security.Cryptography;
using System.Text;
using FitnessPlatform.Contracts;

namespace FitnessPlatform.Application.MasterData;

public static class MasterImportIdentity
{
    public static bool IsValid<T>(MasterImportBatch<T> batch) =>
        batch.Source is { Length: > 0 and <= 50 } && batch.Source.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') &&
        batch.Items is { Count: > 0 and <= 100 } &&
        batch.Items.All(item => item is { Value: not null, ExternalId: { Length: > 0 and <= 180 } } &&
            !string.IsNullOrWhiteSpace(item.ExternalId)) &&
        batch.Items.Select(item => item.ExternalId.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == batch.Items.Count;

    public static Guid Create(string source, string externalId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{source.ToUpperInvariant()}:{externalId.Trim().ToUpperInvariant()}")).AsSpan(0, 16));
}
