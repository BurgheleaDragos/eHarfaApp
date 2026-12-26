using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace eHarfaApp.Shared.Pages;

public partial class SettingsPage: ComponentBase, IDisposable
{
    // The font size is saved only after the user stops typing / tapping for a moment,
    // so the screen is not flooded with "saved" messages for every digit.
    private const int FontSizeSaveDelayMilliseconds = 500;
    private CancellationTokenSource? _fontSizeSave;

    private const int MinFontSize = 10;
    private const int MaxFontSize = 30;

    [Inject]
    private ISettingsService SettingsService { get; set; } = null!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = null!;

    private Settings _settings = null!;
    private List<string> _fontFamilies = [];

    /// <summary>
    /// Saves the theme (Automat / Zi / Noapte). MainLayout listens to
    /// SettingsChanged and applies the new theme immediately.
    /// </summary>
    private async Task OnApplicationColorChanged(ApplicationColor value)
    {
        if (_settings.ApplicationColor == value)
            return;

        _settings.ApplicationColor = value;
        await SaveSettingsAsync().ConfigureAwait(false);
    }
    
    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        _settings = await GetSettingsAsync().ConfigureAwait(false);
        _fontFamilies = await GetFontFamiliesAsync().ConfigureAwait(false);
    }

    private async Task<List<string>> GetFontFamiliesAsync()
    {
        try
        {
            return await SettingsService.GetFontFamiliesFromDatabaseAsync().ConfigureAwait(false);
        }
        catch(OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
        return [];
    }

    private async Task<Settings> GetSettingsAsync()
    {
        try
        {
            return await SettingsService.ReadSettingsFromDatabaseAsync().ConfigureAwait(false);
        }
        catch(OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }

        return SettingsService.GetDefaultSettings();
    }

    // Settings are saved silently: the change itself (theme, font) is the confirmation.
    private async Task SaveSettingsAsync()
    {
        await SettingsService.UpdateSettingsInDatabaseAsync(_settings).ConfigureAwait(false);
    }

    private async Task OnFontSizeChanged(int value)
    {
        _settings.FontSize = value;

        _fontSizeSave?.Cancel();
        _fontSizeSave?.Dispose();
        _fontSizeSave = new CancellationTokenSource();
        var cancellationToken = _fontSizeSave.Token;

        try
        {
            await Task.Delay(FontSizeSaveDelayMilliseconds, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        await SaveSettingsAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        _fontSizeSave?.Cancel();
        _fontSizeSave?.Dispose();
    }

    private async Task OnFontFamilyChanged(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        _settings.FontFamily = value;
        await SaveSettingsAsync().ConfigureAwait(false);
    }

}
