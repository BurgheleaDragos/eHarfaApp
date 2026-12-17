using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using eHarfaApp.Shared.Services;
using eHarfaApp.Web.Client.Services;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddMudServices(config =>
{
    // Short, quick messages: they appear and disappear without slowing the app down.
    config.SnackbarConfiguration.ShowTransitionDuration = 150;
    config.SnackbarConfiguration.HideTransitionDuration = 150;
    config.SnackbarConfiguration.VisibleStateDuration = 2000;
    config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomCenter;
});

// Add device-specific services used by the eHarfaApp.Shared project
builder.Services.AddSingleton<IFormFactor, FormFactor>();
builder.Services.AddSingleton<SqliteDatabase>();
builder.Services.AddScoped<IPdfExportService, WebPdfExportService>();
builder.Services.AddSingleton<ISongService, SongService>();
builder.Services.AddSingleton<ISettingsService, SettingsService>();
builder.Services.AddSingleton<IApiService, ApiService>();
builder.Services.AddScoped<SearchOptions>();
builder.Services.AddScoped<HomeState>();

await builder.Build().RunAsync();
