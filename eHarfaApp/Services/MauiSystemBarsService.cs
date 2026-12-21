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
    public Task SetHiddenAsync(bool hidden)
    {
        return Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(() =>
        {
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
}
