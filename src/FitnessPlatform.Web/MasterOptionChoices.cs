using FitnessPlatform.Contracts;

namespace FitnessPlatform.Web;

internal static class MasterOptionChoices
{
    internal static IEnumerable<string> For(IEnumerable<MasterOptionResponse> options, string category, string saved)
    {
        var values = options.Where(option => option.Category == category).Select(option => option.Value).ToArray();
        return string.IsNullOrWhiteSpace(saved) || values.Contains(saved, StringComparer.Ordinal)
            ? values
            : values.Append(saved);
    }
}
