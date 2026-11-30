using eHarfaApp.Shared.DAL;

namespace eHarfaApp.Shared.Services;

public interface IPdfExportService
{
    Task ExportSongAsync(Song song);
    Task<ShareResult> ShareSongAsync(Song song);

    /// <summary>
    /// Shares the song as plain text (title and lyrics), so it can be sent with
    /// WhatsApp, SMS, Viber, iMessage etc. as a message, not as a file or a link.
    /// </summary>
    Task<ShareResult> ShareSongTextAsync(string title, string text);
}
