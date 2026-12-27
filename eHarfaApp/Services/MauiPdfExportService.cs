using System.Text.RegularExpressions;
using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;

namespace eHarfaApp.Services;

public class MauiPdfExportService : IPdfExportService
{
    public async Task ExportSongAsync(Song song)
    {
        var filePath = await WritePdfToCacheAsync(song);

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = song.Title,
            File = new ShareFile(filePath)
        });
    }

    public async Task<ShareResult> ShareSongAsync(Song song)
    {
        await ExportSongAsync(song);
        return ShareResult.Shared;
    }

    public async Task<ShareResult> ShareSongTextAsync(string title, string text)
    {
        await Share.Default.RequestAsync(new ShareTextRequest
        {
            Title = title,
            Text = text
        });

        return ShareResult.Shared;
    }

    private static async Task<string> WritePdfToCacheAsync(Song song)
    {
        var printableSong = new Song
        {
            Id = song.Id,
            Title = song.Title,
            Scale = song.Scale,
            CategoryId = song.CategoryId,
            Category = song.Category,
            Content = NormalizeContent(song.Content)
        };

        // Building the PDF takes a moment: it runs off the UI thread, so the screen stays responsive.
        var pdfBytes = await Task.Run(() => SongPdfDocument.Generate(printableSong));
        var fileName = $"{ToSafeFileName(song.Title)}.pdf";
        var filePath = Path.Combine(FileSystem.Current.CacheDirectory, fileName);

        DeleteOldPdfs();

        await File.WriteAllBytesAsync(filePath, pdfBytes);
        return filePath;
    }

    /// <summary>Removes the PDFs shared more than a day ago (newer ones may still be in use by the app they were sent to).</summary>
    private static void DeleteOldPdfs()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(FileSystem.Current.CacheDirectory, "*.pdf"))
            {
                if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-1))
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private static string NormalizeContent(string? content)
    {
        return (content ?? string.Empty)
            .Replace("\\r\\n", "\n")
            .Replace("\\n", "\n")
            .Replace("\r\n", "\n")
            .Replace("\r", "\n");
    }

    private static string ToSafeFileName(string title)
    {
        // Preserve Romanian diacritics; they are valid in Android and Windows file names.
        var sanitized = Regex.Replace(title, @"[\x00-\x1F<>:""/\\|?*]", "");
        sanitized = Regex.Replace(sanitized, "\\s+", " ").Trim();
        return string.IsNullOrWhiteSpace(sanitized) ? "song-export" : sanitized;
    }
}
