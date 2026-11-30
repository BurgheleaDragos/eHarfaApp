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
    /// <param name="favoritesOnly">When true, only the songs marked as favorite are returned.</param>
    Task<List<Song>> GetSongSummariesFromDatabaseAsync(string? categoryId, string? searchTerm, SearchOptions? options = null, bool favoritesOnly = false);

    /// <summary>True when the song is in the user's favorites.</summary>
    Task<bool> IsFavoriteAsync(string songId);

    /// <summary>Adds the song to the favorites or removes it from them.</summary>
    Task SetFavoriteAsync(string songId, bool isFavorite);
    Task<List<SongCategory>> GetCategoriesFromDatabaseAsync();
    Task<Song?> GetSongByIdFromDatabaseAsync(string id);
    Task SaveSongsToDatabaseAsync(IEnumerable<Song> songs);
    Task SaveCategoriesToDatabaseAsync(IEnumerable<SongCategory> categories);
    Task UpdateSongInDatabaseAsync(Song song);
    Task UpdateCategoryInDatabaseAsync(SongCategory category);
}
