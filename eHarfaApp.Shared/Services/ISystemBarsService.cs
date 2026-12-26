namespace eHarfaApp.Shared.Services;

/// <summary>
/// Shows, hides or colors the phone's status bar and navigation bar (used by the full screen mode).
/// Registered only by the phone app; on the web the page simply hides its own header and bottom bar.
/// </summary>
public interface ISystemBarsService
{
    Task SetHiddenAsync(bool hidden);

    /// <summary>
    /// Colors ("#RRGGBB") behind the status bar and behind the navigation bar.
    /// <paramref name="bottomIsDark"/> selects light or dark icons on the navigation bar.
    /// </summary>
    Task SetColorsAsync(string topColor, string bottomColor, bool bottomIsDark);
}
