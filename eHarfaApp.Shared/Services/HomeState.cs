namespace eHarfaApp.Shared.Services;

/// <summary>The two views of the home page, switched with the toggle or by swiping.</summary>
public enum HomeView
{
    AllSongs,
    Categories
}

/// <summary>
/// State of the home page and of the song lists, kept while the app is open
/// (scoped service), so the user finds the same view and the same search after
/// opening a song and coming back.
/// </summary>
public sealed class HomeState
{
    private readonly Dictionary<string, string> _searchTexts = new(StringComparer.OrdinalIgnoreCase);

    public HomeView View { get; set; } = HomeView.AllSongs;

    /// <summary>Last search text of a list (all songs when <paramref name="categoryId"/> is null).</summary>
    public string GetSearchText(string? categoryId)
    {
        return _searchTexts.TryGetValue(GetKey(categoryId), out var text) ? text : string.Empty;
    }

    public void SetSearchText(string? categoryId, string? text)
    {
        _searchTexts[GetKey(categoryId)] = text ?? string.Empty;
    }

    private static string GetKey(string? categoryId) => categoryId ?? "*";
}
