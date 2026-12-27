using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace eHarfaApp.Shared.Layout;

public partial class MainLayout : LayoutComponentBase, IDisposable
{
    // Main color of the app (header, buttons, check boxes, active tab): one emerald green, close to the app icon.
    // The same value is used in eHarfaApp/wwwroot/app.css, App.xaml, the Android
    // colors.xml and the splash screen color in eHarfaApp.csproj.
    private const string HeaderColor = "#2E7D5B";

    // The same green, lighter: texts and icons on the dark background of the night theme.
    private const string NightAccent = "#7CC7A2";

    // Day theme: black text on a light cream background (easier on the eyes than pure white).
    private const string DayBackground = "#FAF6EC";
    private const string DaySurface = "#FFFDF8";
    private const string DayText = "#1C1B1A";
    private const string DayTextSecondary = "#5F5A52";
    private const string DayLines = "#E6DFCF";

    // Night theme: light text on a dark background.
    private const string NightBackground = "#121212";
    private const string NightSurface = "#1E1E1E";
    private const string NightText = "#EDEAE4";
    private const string NightTextSecondary = "#B8B2A7";
    private const string NightLines = "#333333";

    [Inject]
    private ISettingsService SettingsService { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    // Registered only by the phone app (colors of the Android status and navigation bars).
    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = null!;

    /// <summary>The four sections of the bottom bar.</summary>
    private enum MainSection
    {
        Songs,
        Favorites,
        Account,
        Settings
    }

    private MainSection _activeSection = MainSection.Songs;

    // True on the pages opened directly from the bottom bar (no back button there).
    private bool _isMainSection = true;
    private MudThemeProvider _mudThemeProvider = null!;
    private bool _isDarkMode;
    private bool _useSystemDarkMode = true;
    private bool _systemIsDarkMode;
    private Settings? _settings;
    private MudTheme _theme = new();

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _settings = await SettingsService.ReadSettingsFromDatabaseAsync();
        }
        catch
        {
            _settings = SettingsService.GetDefaultSettings();
        }
        ApplySettings(_settings);
        SettingsService.SettingsChanged += OnSettingsChanged;

        UpdateNavigationState(NavigationManager.Uri);
        NavigationManager.LocationChanged += OnLocationChanged;
    }

    private void OnLocationChanged(object? sender, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs e)
    {
        UpdateNavigationState(e.Location);
        InvokeAsync(StateHasChanged);
    }

    /// <summary>Selects the active bottom-bar section and the back button from the current page.</summary>
    private void UpdateNavigationState(string uri)
    {
        var path = NavigationManager.ToBaseRelativePath(uri);
        var queryIndex = path.IndexOfAny(new[] { '?', '#' });
        if (queryIndex >= 0)
            path = path[..queryIndex];
        path = path.Trim('/');

        _activeSection = path switch
        {
            _ when path.StartsWith("favorites", StringComparison.OrdinalIgnoreCase) => MainSection.Favorites,
            _ when path.StartsWith("account", StringComparison.OrdinalIgnoreCase) => MainSection.Account,
            _ when path.StartsWith("settings", StringComparison.OrdinalIgnoreCase) => MainSection.Settings,
            _ => MainSection.Songs
        };

        _isMainSection = path.Length == 0
                         || path.Equals("favorites", StringComparison.OrdinalIgnoreCase)
                         || path.Equals("account", StringComparison.OrdinalIgnoreCase)
                         || path.Equals("settings", StringComparison.OrdinalIgnoreCase);
    }

    private async Task NavigateBackAsync()
    {
        await JS.InvokeVoidAsync("eHarfa.navigateBack", "/");
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // "Automat": follow the day/night setting of the phone, from the start
            // of the app and whenever it changes.
            _systemIsDarkMode = await _mudThemeProvider.GetSystemDarkModeAsync();
            if (_useSystemDarkMode)
                _isDarkMode = _systemIsDarkMode;
            await ApplySystemBarColorsAsync();

            // The app is rendered: start hiding the start-up photo first, so it
            // never stays on screen even if something below fails.
            await HideStartupScreenAsync();

            await _mudThemeProvider.WatchSystemDarkModeAsync(OnSystemDarkModeChanged);
            StateHasChanged();
        }
    }

    /// <summary>
    /// Hides the full-screen start-up photo of the mobile app once the app is
    /// rendered (kept at least 1.5 seconds, so it does not just flash).
    /// </summary>
    private async Task HideStartupScreenAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("eHarfa.hideStartupScreen", 700);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    /// <summary>Behind the status bar: the header color; behind the navigation bar: the bottom bar color.</summary>
    private async Task ApplySystemBarColorsAsync()
    {
        try
        {
            if (Services.GetService(typeof(ISystemBarsService)) is ISystemBarsService systemBars)
                await systemBars.SetColorsAsync(HeaderColor, _isDarkMode ? NightSurface : DaySurface, _isDarkMode ? NightBackground : DayBackground, _isDarkMode);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private void ApplySettings(Settings settings)
    {
        _settings = settings;
        _useSystemDarkMode = settings.ApplicationColor == ApplicationColor.Automatic;
        _isDarkMode = _useSystemDarkMode
            ? _systemIsDarkMode
            : settings.ApplicationColor == ApplicationColor.Dark;

        _theme = BuildTheme(settings.FontFamily);
    }

    private static MudTheme BuildTheme(string fontFamily)
    {
        var families = new[] { fontFamily, "Inter", "sans-serif" };
        return new MudTheme
        {
            PaletteLight = new PaletteLight
            {
                Primary = HeaderColor,
                AppbarBackground = HeaderColor,
                AppbarText = "#FFFFFF",
                Background = DayBackground,
                Surface = DaySurface,
                DrawerBackground = DaySurface,
                TextPrimary = DayText,
                TextSecondary = DayTextSecondary,
                LinesDefault = DayLines,
                Divider = DayLines
            },
            PaletteDark = new PaletteDark
            {
                Primary = HeaderColor,
                AppbarBackground = HeaderColor,
                AppbarText = "#FFFFFF",
                Background = NightBackground,
                Surface = NightSurface,
                DrawerBackground = NightSurface,
                TextPrimary = NightText,
                TextSecondary = NightTextSecondary,
                LinesDefault = NightLines,
                Divider = NightLines
            },
            Typography = new Typography
            {
                Default = new DefaultTypography { FontFamily = families },
                H1 = new H1Typography { FontFamily = families },
                H2 = new H2Typography { FontFamily = families },
                H3 = new H3Typography { FontFamily = families },
                H4 = new H4Typography { FontFamily = families },
                H5 = new H5Typography { FontFamily = families },
                H6 = new H6Typography { FontFamily = families },
                Subtitle1 = new Subtitle1Typography { FontFamily = families },
                Subtitle2 = new Subtitle2Typography { FontFamily = families },
                Body1 = new Body1Typography { FontFamily = families },
                Body2 = new Body2Typography { FontFamily = families },
                Button = new ButtonTypography { FontFamily = families },
                Caption = new CaptionTypography { FontFamily = families },
                Overline = new OverlineTypography { FontFamily = families }
            }
        };
    }

    private void OnSettingsChanged(Settings settings)
    {
        // Applied and drawn in one step on the UI thread.
        _ = InvokeAsync(() =>
        {
            ApplySettings(settings);
            StateHasChanged();
            return ApplySystemBarColorsAsync();
        });
    }

    private Task OnSystemDarkModeChanged(bool newValue)
    {
        _systemIsDarkMode = newValue;
        if (_useSystemDarkMode)
        {
            _isDarkMode = newValue;
            return InvokeAsync(() =>
            {
                StateHasChanged();
                return ApplySystemBarColorsAsync();
            });
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        SettingsService.SettingsChanged -= OnSettingsChanged;
        NavigationManager.LocationChanged -= OnLocationChanged;
    }
}
