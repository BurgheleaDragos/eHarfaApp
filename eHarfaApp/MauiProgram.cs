using eHarfaApp.Services;
using eHarfaApp.Shared.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MudBlazor.Services;
using SkiaSharp.Views.Maui.Controls.Hosting;

namespace eHarfaApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseSkiaSharp()
            .ConfigureFonts(fonts => { fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"); });

        // appsettings.json (e.g. the contact address) is packed inside the app.
        var assembly = typeof(MauiProgram).Assembly;
        var settingsName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(".appsettings.json", StringComparison.OrdinalIgnoreCase));
        if (settingsName is not null)
        {
            using var settingsStream = assembly.GetManifestResourceStream(settingsName)!;
            builder.Configuration.AddJsonStream(settingsStream);
        }

        builder.Services.AddSingleton<IFormFactor, FormFactor>();
        builder.Services.AddSingleton<SqliteDatabase>();
        builder.Services.AddSingleton<IPdfExportService, MauiPdfExportService>();
        builder.Services.AddSingleton<ISystemBarsService, MauiSystemBarsService>();
        builder.Services.AddSingleton<ISongService, SongService>();
        builder.Services.AddSingleton<ISettingsService, SettingsService>();
        builder.Services.AddSingleton<IApiService, ApiService>();
        builder.Services.AddScoped<SearchOptions>();
        builder.Services.AddScoped<HomeState>();

        builder.Services.AddMudServices(config =>
        {
            // Short, quick messages: they appear and disappear without slowing the app down.
            config.SnackbarConfiguration.ShowTransitionDuration = 150;
            config.SnackbarConfiguration.HideTransitionDuration = 150;
            config.SnackbarConfiguration.VisibleStateDuration = 2000;
            config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomCenter;
        });
        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
