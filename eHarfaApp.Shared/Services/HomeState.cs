namespace eHarfaApp.Shared.Services;

/// <summary>The two views of the home page, switched with the toggle or by swiping.</summary>
public enum HomeView
{
    AllSongs,
    Categories
}

/// <summary>The first visible row of a song list and how many pixels of it are scrolled out.</summary>
public sealed record ListPosition(int Row, double Offset);

/// <summary>
/// State of the home page and of the song lists, kept while the app is open
/// (scoped service), so the user finds the same view and the same search after
/// opening a song and coming back.
/// </summary>
public sealed class HomeState
{
    private readonly Dictionary<string, ListPosition> _listPositions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _searchTexts = new(StringComparer.OrdinalIgnoreCase);

    public HomeView View { get; set; } = HomeView.AllSongs;

    /// <summary>Last search text of a list, identified by <paramref name="listKey"/>.</summary>
    public string GetSearchText(string listKey)
    {
        return _searchTexts.TryGetValue(listKey, out var text) ? text : string.Empty;
    }

    public void SetSearchText(string listKey, string? text)
    {
        _searchTexts[listKey] = text ?? string.Empty;
    }

    /// <summary>Remembers where a list was when a song was opened from it.</summary>
    public void SaveListPosition(string listKey, ListPosition position)
    {
        _listPositions[listKey] = position;
    }

    /// <summary>The remembered position of a list, used only once (when coming back from the song).</summary>
    public ListPosition? TakeListPosition(string listKey)
    {
        return _listPositions.Remove(listKey, out var position) ? position : null;
    }
}
