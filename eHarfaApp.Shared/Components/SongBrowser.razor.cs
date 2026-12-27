using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace eHarfaApp.Shared.Components;

public partial class SongBrowser : ComponentBase, IAsyncDisposable
{
    private const int SearchDebounceMilliseconds = 200;

    // Rows rendered at first (a few screens); the rest are added in the background,
    // RowsPerPage at a time, until the whole list is rendered (see pdf-export.js).
    private const int InitialRowCount = 80;
    private const int RowsPerPage = 500;

    [Inject]
    public IJSRuntime JS { get; set; } = null!;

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

    /// <summary>When set, only the songs of this favorite list are listed (a list made by the user).</summary>
    [Parameter]
    public int? FavoriteListId { get; set; }

    private bool _showAdvancedSearch;
    private bool _isLoaded;
    private string _search = string.Empty;
    private string? _loadedListKey;
    private CancellationTokenSource? _searchDebounce;
    private int _loadVersion;

    private ElementReference _listElement;
    private DotNetObjectReference<SongBrowser>? _dotNetRef;
    private int _renderedRowCount = InitialRowCount;

    // Set when new results arrive: after they are rendered, the list scrolls
    // back to the top.
    private bool _scrollToTopPending;

    // Where the list was before a song was opened: restored after the first load.
    private ListPosition? _positionToRestore;
    private bool _openingSong;
    private bool _loadFailed;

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
    private string ListKey => FavoriteListId is { } listId
        ? $"favorites/{listId}"
        : FavoritesOnly ? "favorites" : CategoryId ?? "all";

    protected override async Task OnParametersSetAsync()
    {
        if (_isLoaded && _loadedListKey == ListKey)
            return;

        _loadedListKey = ListKey;
        // Restore the last search of this list (e.g. after opening a song and coming back).
        _search = HomeState.GetSearchText(ListKey);
        _positionToRestore = HomeState.TakeListPosition(ListKey);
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
            var songs = await SongService.GetSongSummariesFromDatabaseAsync(CategoryId, Search, SearchOptions, FavoritesOnly, FavoriteListId).ConfigureAwait(false);

            // The list is changed only on the UI thread, never while it is being rendered.
            await InvokeAsync(() =>
            {
                if (loadVersion != Volatile.Read(ref _loadVersion))
                    return;

                Songs = songs;
                _isLoaded = true;
                _loadFailed = false;
                // Coming back from a song: enough rows to show the same place at once.
                _renderedRowCount = InitialRowCount + (_positionToRestore?.Row ?? 0);
                _scrollToTopPending = true;
                StateHasChanged();
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            await InvokeAsync(() =>
            {
                if (loadVersion != Volatile.Read(ref _loadVersion))
                    return;

                _loadFailed = true;
                _isLoaded = true;
                StateHasChanged();
            });
        }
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

    private async Task SelectSong(string? songId)
    {
        // A quick second tap must not open the song twice.
        if (string.IsNullOrEmpty(songId) || _openingSong)
            return;

        _openingSong = true;

        try
        {
            var position = await JS.InvokeAsync<ListPosition?>("eHarfa.getListPosition", _listElement);
            if (position is not null)
                HomeState.SaveListPosition(ListKey, position);
        }
        catch (Exception ex)
        {
            // Only the position is lost; the song still opens.
            Console.WriteLine(ex.Message);
        }

        NavigationManager.NavigateTo(RoutingLinks.GetSongPageLink(songId));
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (firstRender)
            {
                _dotNetRef = DotNetObjectReference.Create(this);
                await JS.InvokeVoidAsync("eHarfa.initListPaging", _listElement, _dotNetRef);
            }

            if (_scrollToTopPending)
            {
                _scrollToTopPending = false;
                var position = _positionToRestore;
                _positionToRestore = null;
                await JS.InvokeVoidAsync("eHarfa.resetListPaging", _listElement, position);
            }
        }
        catch (JSDisconnectedException)
        {
            // The page is closing.
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    /// <summary>
    /// Called from JavaScript in the background: renders the next rows.
    /// Returns true while there are more rows.
    /// </summary>
    [JSInvokable]
    public async Task<bool> ShowMoreSongs()
    {
        var hasMore = false;

        await InvokeAsync(() =>
        {
            if (_renderedRowCount >= Songs.Count)
                return;

            _renderedRowCount += RowsPerPage;
            hasMore = _renderedRowCount < Songs.Count;
            StateHasChanged();
        });

        return hasMore;
    }

    public async ValueTask DisposeAsync()
    {
        _searchDebounce?.Cancel();
        _searchDebounce?.Dispose();

        try
        {
            await JS.InvokeVoidAsync("eHarfa.disposeListPaging", _listElement);
        }
        catch (JSDisconnectedException)
        {
            // The WebView has already been disposed.
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        _dotNetRef?.Dispose();
    }
}
