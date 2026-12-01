using System.Net.Http.Json;
using FitnessPlatform.Application.Recipes;
using FitnessPlatform.Contracts.Recipes;

namespace FitnessPlatform.Infrastructure.Recipes;

public sealed class WikibooksRecipeSource(HttpClient http) : IMasterDataSource<ImportRecipe>
{
    public string Source => "wikibooks";

    private static readonly IReadOnlyDictionary<string, string> Categories = new Dictionary<string, string>
    {
        ["african"] = "African", ["american"] = "American", ["caribbean"] = "Caribbean",
        ["chinese"] = "Chinese", ["emirati"] = "Emirati", ["french"] = "French", ["indian"] = "Indian",
        ["italian"] = "Italian", ["japanese"] = "Japanese", ["korean"] = "Korean",
        ["latin-american"] = "Latin American", ["mediterranean"] = "Mediterranean", ["mexican"] = "Mexican",
        ["middle-eastern"] = "Middle Eastern", ["pakistani"] = "Pakistani", ["southeast-asian"] = "Southeast Asian",
        ["thai"] = "Thai", ["turkish"] = "Turkish", ["vietnamese"] = "Vietnamese"
    };

    public async Task<IReadOnlyList<ImportRecipe>> ReadAsync(string category, CancellationToken ct)
    {
        if (!Categories.TryGetValue(category, out var label)) return [];
        var title = Uri.EscapeDataString($"Category:{label} recipes");
        var response = await http.GetFromJsonAsync<WikiResponse>(
            $"w/api.php?action=query&format=json&list=categorymembers&cmtype=page&cmlimit=50&cmtitle={title}", ct);
        const string prefix = "Cookbook:";
        return (response?.Query?.CategoryMembers ?? []).Where(item =>
                item.Title.StartsWith(prefix, StringComparison.Ordinal) && item.Title.Length is > 9 and <= 180)
            .Select(item => new ImportRecipe(item.Title.Replace(' ', '_'),
                item.Title[prefix.Length..], category,
                $"https://en.wikibooks.org/wiki/{Uri.EscapeDataString(item.Title.Replace(' ', '_'))}")).ToList();
    }

    private sealed record WikiResponse(WikiQuery? Query);
    private sealed record WikiQuery(List<WikiPage>? CategoryMembers);
    private sealed record WikiPage(string Title);
}
