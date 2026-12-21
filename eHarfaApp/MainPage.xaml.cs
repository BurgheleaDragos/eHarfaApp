namespace eHarfaApp;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();

        // The web view is white until the page is drawn; make it the start-up green,
        // so the start goes green -> photo with no white flash in between.
        blazorWebView.BlazorWebViewInitialized += (_, e) =>
        {
#if ANDROID
            e.WebView.SetBackgroundColor(Android.Graphics.Color.ParseColor("#5B8C6A"));
#endif
        };
    }
}