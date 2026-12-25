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
    /// <param name="favoritesOnly">When true, only the songs that are in at least one favorite list are returned.</param>
    /// <param name="favoriteListId">When set, only the songs of this favorite list are returned.</param>
    Task<List<Song>> GetSongSummariesFromDatabaseAsync(string? categoryId, string? searchTerm, SearchOptions? options = null, bool favoritesOnly = false, int? favoriteListId = null);

    /// <summary>True when the song is in at least one of the user's favorite lists.</summary>
    Task<bool> IsFavoriteAsync(string songId);

    /// <summary>The user's favorite lists (e.g. "Slujire Suceava"), in the order they were made, with their song counts.</summary>
    Task<List<FavoriteList>> GetFavoriteListsAsync();

    /// <summary>The favorite list with this id, or null when it does not exist (any more).</summary>
    Task<FavoriteList?> GetFavoriteListAsync(int listId);

    /// <summary>Makes a new, empty favorite list.</summary>
    Task<FavoriteList> CreateFavoriteListAsync(string name);

    Task RenameFavoriteListAsync(int listId, string name);

    /// <summary>Deletes the list (the songs themselves stay in the app).</summary>
    Task DeleteFavoriteListAsync(int listId);

    /// <summary>The ids of the favorite lists that contain the song.</summary>
    Task<HashSet<int>> GetFavoriteListIdsForSongAsync(string songId);

    /// <summary>Adds the song to a favorite list or removes it from that list.</summary>
    Task SetSongInFavoriteListAsync(int listId, string songId, bool inList);
    Task<List<SongCategory>> GetCategoriesFromDatabaseAsync();
    Task<Song?> GetSongByIdFromDatabaseAsync(string id);
    Task SaveSongsToDatabaseAsync(IEnumerable<Song> songs);
    Task SaveCategoriesToDatabaseAsync(IEnumerable<SongCategory> categories);
    Task UpdateSongInDatabaseAsync(Song song);
    Task UpdateCategoryInDatabaseAsync(SongCategory category);
}
