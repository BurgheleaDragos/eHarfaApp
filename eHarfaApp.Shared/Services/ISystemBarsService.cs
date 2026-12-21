namespace eHarfaApp.Shared.Services;

/// <summary>
/// Shows or hides the phone's status bar and navigation bar (used by the full screen mode).
/// Registered only by the phone app; on the web the page simply hides its own header and bottom bar.
/// </summary>
public interface ISystemBarsService
{
    Task SetHiddenAsync(bool hidden);
}
