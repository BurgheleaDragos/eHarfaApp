using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Pages;

namespace eHarfaApp.Shared.Services;

public interface ISongService
{
    Task<List<Song>> GetSongsAsync();
    Task<List<SongCategory>> GetCategoriesAsync();
    Task<Song> GetSongByIdAsync(string id);
    /// <summary>
    /// Returns the songs of a category, or of all categories when <paramref name="categoryId"/> is null,
    /// optionally filtered by a search text.
    /// </summary>
    Task<List<Song>> GetSongSummariesFromDatabaseAsync(string? categoryId, string? searchTerm, SearchOptions? options = null);
    Task<List<SongCategory>> GetCategoriesFromDatabaseAsync();
    Task<Song?> GetSongByIdFromDatabaseAsync(string id);
    Task SaveSongsToDatabaseAsync(IEnumerable<Song> songs);
    Task SaveCategoriesToDatabaseAsync(IEnumerable<SongCategory> categories);
    Task UpdateSongInDatabaseAsync(Song song);
    Task UpdateCategoryInDatabaseAsync(SongCategory category);
}
