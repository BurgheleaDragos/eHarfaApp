using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace eHarfaApp.Shared.Pages;

public partial class HomePage: ComponentBase, IDisposable
{
    private const int SearchDebounceMilliseconds = 300;

    [Inject]
    public ISongService SongService { get; set; } = null!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = null!;

    [Inject]
    public SearchOptions SearchOptions { get; set; } = null!;

    private bool _showAdvancedSearch;

    private string _search = string.Empty;
    private int _selectedCategory;
    private CancellationTokenSource? _searchDebounce;
    private int _loadVersion;

    // Changed every time a new list is loaded. It is used as @key for the list
    // container, so the list (and its Virtualize component) is recreated from
    // scratch and the scroll position starts again from the top.
    private int _listVersion;

    private string Search
    {
        get => _search;
        set
        {
            if (_search == value) return;
            _search = value;
            DebounceSearch();
        }
    }

    private int SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (_selectedCategory == value) return;
            _selectedCategory = value;
            _ = LoadSelectedCategorySongsAsync();
        }
    }

    private List<Song> CategorySongs { get; set; } = [];
    private List<SongCategory> Categories { get; set; } = [];
    private string PageTitle => Categories.Count == 0 ? "Cântări" : Categories[SelectedCategory].Title;

    protected override async Task OnInitializedAsync()
    {
        await GetSongCategoriesAsync();
        await LoadSelectedCategorySongsAsync();
        await base.OnInitializedAsync();
    }

    private void HandleSwipe(SwipeEventArgs e)
    {
        var maxTabs = Categories.Count;

        if (e.SwipeDirection == SwipeDirection.RightToLeft && SelectedCategory < maxTabs - 1)
        {
            SelectedCategory++;
        }
        else if (e.SwipeDirection == SwipeDirection.LeftToRight && SelectedCategory > 0)
        {
            SelectedCategory--;
        }
    }

    private Task ShowPreviousCategoryAsync()
    {
        if (SelectedCategory > 0)
            SelectedCategory--;

        return Task.CompletedTask;
    }

    private Task ShowNextCategoryAsync()
    {
        if (SelectedCategory < Categories.Count - 1)
            SelectedCategory++;

        return Task.CompletedTask;
    }

    private async Task GetSongCategoriesAsync()
    {
        try
        {
            Categories = await SongService.GetCategoriesFromDatabaseAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        if (SelectedCategory >= Categories.Count)
        {
            SelectedCategory = 0;
        }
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

        await LoadSelectedCategorySongsAsync().ConfigureAwait(false);
    }

    private async Task LoadSelectedCategorySongsAsync()
    {
        // Several loads can run at the same time (typing, changing category).
        // Only the most recent one is allowed to update the list, so an older,
        // slower query can never overwrite newer results.
        var loadVersion = Interlocked.Increment(ref _loadVersion);

        if (Categories.Count == 0)
        {
            CategorySongs = [];
            return;
        }

        try
        {
            var categoryId = Categories[SelectedCategory].Id;
            var songs = await SongService.GetSongSummariesFromDatabaseAsync(categoryId, Search, SearchOptions).ConfigureAwait(false);

            if (loadVersion != Volatile.Read(ref _loadVersion))
                return;

            CategorySongs = songs;
            _listVersion++;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>True when an advanced search option differs from its default value.</summary>
    private bool HasCustomSearchOptions => SearchOptions.WithDiacritics || !SearchOptions.IgnoreWordOrder;

    private void ToggleAdvancedSearch()
    {
        _showAdvancedSearch = !_showAdvancedSearch;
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
            : LoadSelectedCategorySongsAsync();
    }

    private static string GetSongDisplayText(Song song)
    {
        return $"{song.Number}. {song.Title}";
    }

    private void SelectSong(string? arg)
    {
        if (string.IsNullOrEmpty(arg))
            return;

        NavigationManager.NavigateTo(RoutingLinks.GetSongPageLink(arg));
    }

    public void Dispose()
    {
        _searchDebounce?.Cancel();
        _searchDebounce?.Dispose();
    }
}
