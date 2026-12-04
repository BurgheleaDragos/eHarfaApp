using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;

namespace eHarfaApp.Shared.Components;

public partial class SongBrowser : ComponentBase, IDisposable
{
    private const int SearchDebounceMilliseconds = 300;

    [Inject]
    public ISongService SongService { get; set; } = null!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = null!;

    [Inject]
    public SearchOptions SearchOptions { get; set; } = null!;

    [Inject]
    public HomeState HomeState { get; set; } = null!;

    /// <summary>The category whose songs are listed; null lists all the songs.</summary>
    [Parameter]
    public string? CategoryId { get; set; }

    /// <summary>When true, only the favorite songs are listed (the Favorite page).</summary>
    [Parameter]
    public bool FavoritesOnly { get; set; }

    private bool _showAdvancedSearch;
    private bool _isLoaded;
    private string _search = string.Empty;
    private string? _loadedListKey;
    private CancellationTokenSource? _searchDebounce;
    private int _loadVersion;

    // Changed every time a new list is loaded. It is used as @key for the list
    // container, so the list is recreated and the scroll starts from the top.
    private int _listVersion;

    private List<Song> Songs { get; set; } = [];

    private string Search
    {
        get => _search;
        set
        {
            value ??= string.Empty;
            if (_search == value) return;
            _search = value;
            HomeState.SetSearchText(ListKey, value);
            DebounceSearch();
        }
    }

    /// <summary>Identifies this list, to remember its last search.</summary>
    private string ListKey => FavoritesOnly ? "favorites" : CategoryId ?? "all";

    protected override async Task OnParametersSetAsync()
    {
        if (_isLoaded && _loadedListKey == ListKey)
            return;

        _loadedListKey = ListKey;
        // Restore the last search of this list (e.g. after opening a song and coming back).
        _search = HomeState.GetSearchText(ListKey);
        await LoadSongsAsync();
    }

    private void DebounceSearch()
    {
        _searchDebounce?.Cancel();
        _searchDebounce?.Dispose();

        var cts = new CancellationTokenSource();
        _searchDebounce = cts;
        _ = DebouncedLoadAsync(cts.Token);
    }

    private async Task DebouncedLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(SearchDebounceMilliseconds, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested) return;

        await LoadSongsAsync().ConfigureAwait(false);
    }

    private async Task LoadSongsAsync()
    {
        // Several loads can run at the same time (typing, changing an option).
        // Only the most recent one is allowed to update the list, so an older,
        // slower query can never overwrite newer results.
        var loadVersion = Interlocked.Increment(ref _loadVersion);

        try
        {
            var songs = await SongService.GetSongSummariesFromDatabaseAsync(CategoryId, Search, SearchOptions, FavoritesOnly).ConfigureAwait(false);

            if (loadVersion != Volatile.Read(ref _loadVersion))
                return;

            Songs = songs;
            _isLoaded = true;
            _listVersion++;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>True when an advanced search option differs from its default value.</summary>
    private bool HasCustomSearchOptions =>
        SearchOptions.SearchInLyrics || SearchOptions.WithDiacritics || !SearchOptions.IgnoreWordOrder;

    private void ToggleAdvancedSearch()
    {
        _showAdvancedSearch = !_showAdvancedSearch;
    }

    private Task OnSearchInLyricsChanged(bool searchInLyrics)
    {
        SearchOptions.SearchInLyrics = searchInLyrics;
        return ReloadSearchResultsAsync();
    }

    private Task OnWithDiacriticsChanged(bool withDiacritics)
    {
        SearchOptions.WithDiacritics = withDiacritics;
        return ReloadSearchResultsAsync();
    }

    private Task OnIgnoreWordOrderChanged(bool ignoreWordOrder)
    {
        SearchOptions.IgnoreWordOrder = ignoreWordOrder;
        return ReloadSearchResultsAsync();
    }

    /// <summary>Reloads the list only when there is a search text the new option applies to.</summary>
    private Task ReloadSearchResultsAsync()
    {
        return string.IsNullOrWhiteSpace(Search)
            ? Task.CompletedTask
            : LoadSongsAsync();
    }

    private void SelectSong(string? songId)
    {
        if (string.IsNullOrEmpty(songId))
            return;

        NavigationManager.NavigateTo(RoutingLinks.GetSongPageLink(songId));
    }

    public void Dispose()
    {
        _searchDebounce?.Cancel();
        _searchDebounce?.Dispose();
    }
}
