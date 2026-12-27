using eHarfaApp.Shared.Services;
#if ANDROID
using AndroidX.Core.View;
#endif

namespace eHarfaApp.Services;

/// <summary>
/// Full screen on the phone: hides the status bar and the navigation bar.
/// They can still be shown for a moment by swiping from the edge of the screen.
/// </summary>
public class MauiSystemBarsService : ISystemBarsService
{
    private string? _topColor;
    private string? _bottomColor;
    private string? _pageColor;
    private bool _hidden;

    public Task SetHiddenAsync(bool hidden)
    {
        return Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(() =>
        {
            _hidden = hidden;
            ApplyColors();

#if ANDROID
            var window = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window;
            if (window?.DecorView is null)
                return;

            var controller = WindowCompat.GetInsetsController(window, window.DecorView);
            if (controller is null)
                return;

            // In full screen the lyrics may also use the area around the camera.
            if (OperatingSystem.IsAndroidVersionAtLeast(28) && window.Attributes is { } attributes)
            {
                attributes.LayoutInDisplayCutoutMode = hidden
                    ? Android.Views.LayoutInDisplayCutoutMode.ShortEdges
                    : Android.Views.LayoutInDisplayCutoutMode.Default;
                window.Attributes = attributes;
            }

            if (hidden)
            {
                controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
                controller.Hide(WindowInsetsCompat.Type.SystemBars());
            }
            else
            {
                controller.Show(WindowInsetsCompat.Type.SystemBars());
            }
#endif
        });
    }

    public Task SetColorsAsync(string topColor, string bottomColor, string pageColor, bool bottomIsDark)
    {
        return Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(() =>
        {
            _topColor = topColor;
            _bottomColor = bottomColor;
            _pageColor = pageColor;
            ApplyColors();

#if ANDROID
            var window = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window;
            if (window?.DecorView is null || WindowCompat.GetInsetsController(window, window.DecorView) is not { } controller)
                return;

            controller.AppearanceLightStatusBars = false; // white icons on the green header
            controller.AppearanceLightNavigationBars = !bottomIsDark;
#endif
        });
    }

    /// <summary>
    /// The page is visible only behind the system bars (the web view covers the rest), so its
    /// upper half colors the status bar and its lower half the navigation bar. In full screen
    /// the place of the hidden bars (next to the camera) gets the color of the lyrics page.
    /// </summary>
    private void ApplyColors()
    {
        if (_topColor is null || _bottomColor is null || _pageColor is null ||
            Application.Current?.Windows.FirstOrDefault()?.Page is not { } page)
            return;

        var top = Color.FromArgb(_hidden ? _pageColor : _topColor);
        var bottom = Color.FromArgb(_hidden ? _pageColor : _bottomColor);
        page.Background = new LinearGradientBrush(
            [new GradientStop(top, 0f), new GradientStop(top, 0.5f), new GradientStop(bottom, 0.5f), new GradientStop(bottom, 1f)],
            new Point(0, 0),
            new Point(0, 1));
    }
}
