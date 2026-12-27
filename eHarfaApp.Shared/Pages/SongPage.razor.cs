using System.Net;
using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;

namespace eHarfaApp.Shared.Pages;

public partial class SongPage : ComponentBase, IAsyncDisposable
{
    private const double MinFontSize = 0.7;
    private const double MaxFontSize = 2.5;

    [Inject]
    private ISnackbar Snackbar { get; set; } = null!;

    [Inject]
    private ISongService SongService { get; set; } = null!;

    [Inject]
    private IPdfExportService PdfExportService { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    // Registered only by the phone app (hides the Android status and navigation bars).
    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = null!;

    [Parameter]
    public string Id { get; set; } = string.Empty;

    private Song? Song { get; set; }
    private bool _isFavorite;
    private bool _actionsOpen;
    private bool _listsSheetOpen;
    private bool _sheetCreating;
    private string _newListName = string.Empty;
    private List<FavoriteList> _favoriteLists = [];
    private HashSet<int> _songListIds = [];
    private bool _isFullScreen;
    private bool _creatingList;
    private IDisposable? _backHandler;
    private double _fontSize = 1.0;
    private string ContentStyle => $"font-size:{_fontSize.ToString(System.Globalization.CultureInfo.InvariantCulture)}rem;";
    private DotNetObjectReference<SongPage>? _dotNetRef;
    private MarkupString FormattedContent =>
        new(FormatSongContent(Song?.Content));

    protected override void OnInitialized()
    {
        _backHandler = NavigationManager.RegisterLocationChangingHandler(OnLocationChangingAsync);
    }

    /// <summary>
    /// Back (the phone's button or the arrow) first closes what is open over the song:
    /// the lists sheet, the actions, the full screen. Only then it leaves the song.
    /// </summary>
    private async ValueTask OnLocationChangingAsync(LocationChangingContext context)
    {
        // A tap on a link (the bottom bar) always goes to that page.
        if (context.IsNavigationIntercepted || !(_listsSheetOpen || _actionsOpen || _isFullScreen))
            return;

        context.PreventNavigation();

        if (_listsSheetOpen)
            CloseListsSheet();
        else if (_actionsOpen)
            CloseActions();
        else
            await SetFullScreenAsync(false);

        StateHasChanged();
    }

    protected override async Task OnParametersSetAsync()
    {
        Song = await GetSongByIdAsync(Id);

        try
        {
            _isFavorite = Song is not null && await SongService.IsFavoriteAsync(Song.Id);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _dotNetRef = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync(
                "eHarfa.initSongGestures",
                "song-content",
                GetSongTextForClipboard(),
                _dotNetRef);
        }
    }

    [JSInvokable]
    public void OnFontSizeChanged(double fontSize)
    {
        _fontSize = Math.Clamp(fontSize, MinFontSize, MaxFontSize);
        StateHasChanged();
    }

    [JSInvokable]
    public void OnSongCopied(bool copied)
    {
        // A successful copy is confirmed by a short vibration (zoom.js); only a failure is shown.
        if (!copied)
            Snackbar.Add("Copierea nu este disponibilă pe acest dispozitiv.", Severity.Error);
    }

    private async Task<Song?> GetSongByIdAsync(string id)
    {
        try
        {
            return await SongService.GetSongByIdFromDatabaseAsync(id);
        }
        catch(OperationCanceledException) { }
        catch (Exception)
        {
            return null;
        }
        
        return null;
    }

    /// <summary>Opens the "Adaugă în favorite" sheet with the user's lists.</summary>
    private async Task OpenListsSheetAsync()
    {
        if (Song == null)
            return;

        try
        {
            _favoriteLists = await SongService.GetFavoriteListsAsync();
            _songListIds = await SongService.GetFavoriteListIdsForSongAsync(Song.Id);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        _sheetCreating = false;
        _newListName = string.Empty;
        _listsSheetOpen = true;
    }

    private void CloseListsSheet()
    {
        _listsSheetOpen = false;
        _sheetCreating = false;
    }

    /// <summary>Adds the song to the list or takes it out; the tick changes at once.</summary>
    private async Task ToggleSongInListAsync(int listId)
    {
        if (Song == null)
            return;

        var inList = !_songListIds.Contains(listId);
        SetLocalMembership(listId, inList);

        try
        {
            await SongService.SetSongInFavoriteListAsync(listId, Song.Id, inList);
        }
        catch (Exception ex)
        {
            SetLocalMembership(listId, !inList);
            Snackbar.Add($"Favoritele nu au putut fi salvate: {ex.Message}", Severity.Error);
        }
    }

    private void SetLocalMembership(int listId, bool inList)
    {
        if (inList)
            _songListIds.Add(listId);
        else
            _songListIds.Remove(listId);

        var list = _favoriteLists.FirstOrDefault(l => l.Id == listId);
        if (list != null)
            list.SongCount = Math.Max(0, list.SongCount + (inList ? 1 : -1));

        _isFavorite = _songListIds.Count > 0;
    }

    private async Task OnNewListKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == "Enter")
            await CreateListWithSongAsync();
    }

    /// <summary>Makes a new list and puts this song in it.</summary>
    private async Task CreateListWithSongAsync()
    {
        if (Song == null || _creatingList || string.IsNullOrWhiteSpace(_newListName))
            return;

        // Quick repeated taps make only one list.
        _creatingList = true;
        try
        {
            var list = await SongService.CreateFavoriteListAsync(_newListName);
            await SongService.SetSongInFavoriteListAsync(list.Id, Song.Id, true);
            list.SongCount = 1;
            _favoriteLists.Add(list);
            _songListIds.Add(list.Id);
            _isFavorite = true;
            _newListName = string.Empty;
            _sheetCreating = false;
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Lista nu a putut fi creată: {ex.Message}", Severity.Error);
        }
        finally
        {
            _creatingList = false;
        }
    }

    /// <summary>Shares the title and the lyrics as text (WhatsApp, SMS, Viber, iMessage...).</summary>
    private async Task ShareSongTextAsync()
    {
        if (Song == null)
        {
            Snackbar.Add("Cântarea nu a putut fi distribuită.", Severity.Error);
            return;
        }

        try
        {
            var text = $"{GetSongTextForClipboard()}\n\n— trimis din aplicația eHarfa";
            await PdfExportService.ShareSongTextAsync(Song.Title, text);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Distribuirea a eșuat: {ex.Message}", Severity.Error);
        }
    }

    private void ToggleActions()
    {
        _actionsOpen = !_actionsOpen;
    }

    private void CloseActions()
    {
        _actionsOpen = false;
    }

    /// <summary>Closes the actions menu at once, then runs the chosen action.</summary>
    private async Task RunActionAsync(Func<Task> action)
    {
        _actionsOpen = false;
        StateHasChanged();
        await action();
    }

    private Task ToggleFullScreenAsync() => SetFullScreenAsync(!_isFullScreen);

    /// <summary>
    /// Full screen: hides the header, the bottom bar and (on the phone) the system bars,
    /// so only the lyrics are shown. Useful especially in landscape.
    /// </summary>
    private async Task SetFullScreenAsync(bool fullScreen)
    {
        _isFullScreen = fullScreen;

        try
        {
            if (Services.GetService(typeof(ISystemBarsService)) is ISystemBarsService systemBars)
                await systemBars.SetHiddenAsync(fullScreen);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        try
        {
            await JS.InvokeVoidAsync("eHarfa.setFullScreen", fullScreen);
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

    private Task ExportPdfAsync() => ExportPDF(new MouseEventArgs());

    private async Task ExportPDF(MouseEventArgs arg)
    {
        if (Song == null)
        {
            Snackbar.Add("Cântarea nu a putut fi exportată.", Severity.Error);
            return;
        }

        try
        {
            await PdfExportService.ExportSongAsync(Song);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Exportul PDF a eșuat: {ex.Message}", Severity.Error);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _backHandler?.Dispose();

        // First the gestures: the next song may open while the system bars are coming back,
        // and its own gestures must not be the ones removed here.
        try
        {
            await JS.InvokeVoidAsync("eHarfa.disposeSongGestures", "song-content");
        }
        catch (JSDisconnectedException)
        {
            // The WebView has already been disposed.
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        // Leaving the song always brings back the header, the bottom bar and the system bars.
        if (_isFullScreen)
            await SetFullScreenAsync(false);

        _dotNetRef?.Dispose();
    }

    private static string FormatSongContent(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        // The lyrics are plain text: any HTML in them is shown, never run.
        return WebUtility.HtmlEncode(NormalizeSongContent(content))
            .Replace("\n", "<br />");
    }

    private static string NormalizeSongContent(string? content)
    {
        return (content ?? string.Empty)
            .Replace("\\r\\n", "\n")
            .Replace("\\n", "\n")
            .Replace("\r\n", "\n")
            .Replace("\r", "\n");
    }

    private string GetSongTextForClipboard()
    {
        return Song is null
            ? string.Empty
            : $"{Song.Title}\n\n{NormalizeSongContent(Song.Content)}";
    }
}
