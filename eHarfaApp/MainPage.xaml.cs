namespace eHarfaApp;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();

#if ANDROID
        // Bottom edge: keep clear of the keyboard too, not only of the navigation bar.
        SafeAreaEdges = new SafeAreaEdges(
            SafeAreaRegions.Container,
            SafeAreaRegions.Container,
            SafeAreaRegions.Container,
            SafeAreaRegions.Container | SafeAreaRegions.SoftInput);
#endif

        // The web view is white until the page is drawn; make it the start-up green,
        // so the start goes green -> photo with no white flash in between.
        blazorWebView.BlazorWebViewInitialized += (_, e) =>
        {
#if ANDROID
            e.WebView.SetBackgroundColor(Android.Graphics.Color.ParseColor("#2E7D5B"));
#endif
        };
    }
}