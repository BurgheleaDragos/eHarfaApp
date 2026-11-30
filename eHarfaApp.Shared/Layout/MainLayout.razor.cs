using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace eHarfaApp.Shared.Layout;

public partial class MainLayout : LayoutComponentBase, IDisposable
{
    private const string HeaderColor = "#512BDF";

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

    private bool _drawerOpen = true;
    private bool _disableBackBtn = false;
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
    }

    private void DrawerToggle()
    {
        _drawerOpen = !_drawerOpen;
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

            await _mudThemeProvider.WatchSystemDarkModeAsync(OnSystemDarkModeChanged);
            StateHasChanged();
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
        ApplySettings(settings);
        InvokeAsync(StateHasChanged);
    }

    private Task OnSystemDarkModeChanged(bool newValue)
    {
        _systemIsDarkMode = newValue;
        if (_useSystemDarkMode)
        {
            _isDarkMode = newValue;
            return InvokeAsync(StateHasChanged);
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        SettingsService.SettingsChanged -= OnSettingsChanged;
    }
}
