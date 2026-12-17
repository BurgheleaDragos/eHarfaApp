using System.Collections.Concurrent;
using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Helper;
using MudBlazor;

namespace eHarfaApp.Shared.Services;

public class SongService(SqliteDatabase sqliteDatabase) : ISongService
{
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private readonly SemaphoreSlim _favoriteWriteLock = new(1, 1);
    private readonly ConcurrentDictionary<string, byte> _favorites = new(StringComparer.Ordinal);
    private volatile SongIndex? _index;

    public Task<List<Song>> GetSongsAsync()
    {
        return Task.FromResult(SeedData.ImportInitialSongs());
    }

    public Task<List<SongCategory>> GetCategoriesAsync()
    {
        return Task.FromResult(SeedData.CreateCategories());
    }

    public async Task<Song> GetSongByIdAsync(string id)
    {
        var songs = await Task.FromResult(SeedData.ImportInitialSongs());
        return songs.First(song => song.Id == id);
    }

    public async Task<List<Song>> GetSongSummariesFromDatabaseAsync(string? categoryId, string? searchTerm, SearchOptions? options = null, bool favoritesOnly = false)
    {
        var index = await GetIndexAsync().ConfigureAwait(false);
        options ??= new SearchOptions();

        var search = options.WithDiacritics
            ? TextNormalizer.NormalizeKeepDiacritics(searchTerm)
            : TextNormalizer.Normalize(searchTerm);

        // With "Ignoră ordinea cuvintelor" every word must appear (in any order),
        // otherwise the exact phrase must appear.
        var terms = search.Length == 0
            ? Array.Empty<string>()
            : options.IgnoreWordOrder
                ? search.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray()
                : new[] { search };

        // Searching the lyrics of thousands of songs is CPU work: keep it off the UI thread.
        return terms.Length == 0
            ? FilterSongs(index, categoryId, terms, options, favoritesOnly)
            : await Task.Run(() => FilterSongs(index, categoryId, terms, options, favoritesOnly)).ConfigureAwait(false);
    }

    /// <summary>
    /// The songs of a category (or all), optionally only the favorites, that
    /// contain every search term. The index is already sorted alphabetically.
    /// </summary>
    private List<Song> FilterSongs(SongIndex index, string? categoryId, string[] terms, SearchOptions options, bool favoritesOnly)
    {
        var songs = new List<Song>();

        foreach (var entry in index.Entries)
        {
            var song = entry.Summary;

            if (categoryId != null && !string.Equals(song.CategoryId, categoryId, StringComparison.Ordinal))
                continue;

            if (favoritesOnly && !_favorites.ContainsKey(song.Id))
                continue;

            if (terms.Length > 0)
            {
                var text = entry.GetSearchText(options);
                if (!terms.All(term => text.Contains(term, StringComparison.Ordinal)))
                    continue;
            }

            songs.Add(song);
        }

        return songs;
    }

    public async Task<bool> IsFavoriteAsync(string songId)
    {
        await GetIndexAsync().ConfigureAwait(false);
        return _favorites.ContainsKey(songId);
    }

    public async Task SetFavoriteAsync(string songId, bool isFavorite)
    {
        await GetIndexAsync().ConfigureAwait(false);

        // The change is visible immediately; the database is updated in the background.
        if (isFavorite)
            _favorites[songId] = 0;
        else
            _favorites.TryRemove(songId, out _);

        await Task.Run(() => SaveFavoriteAsync(songId)).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the current favorite state of the song. Writes are serialized and
    /// always use the latest state, so quick add/remove taps end up correct.
    /// </summary>
    private async Task SaveFavoriteAsync(string songId)
    {
        await _favoriteWriteLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await using var connection = sqliteDatabase.CreateConnection();
            await connection.OpenAsync().ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            if (_favorites.ContainsKey(songId))
            {
                command.CommandText =
                    """
                    INSERT OR IGNORE INTO Favorites (SongId, AddedAt)
                    VALUES (@SongId, @AddedAt);
                    """;
                command.Parameters.AddWithValue("@AddedAt", DateTime.UtcNow.ToString("O"));
            }
            else
            {
                command.CommandText = "DELETE FROM Favorites WHERE SongId = @SongId;";
            }

            command.Parameters.AddWithValue("@SongId", songId);
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
        finally
        {
            _favoriteWriteLock.Release();
        }
    }

    public async Task<List<SongCategory>> GetCategoriesFromDatabaseAsync()
    {
        var index = await GetIndexAsync().ConfigureAwait(false);
        return index.Categories.ToList();
    }

    public async Task<Song?> GetSongByIdFromDatabaseAsync(string id)
    {
        var index = await GetIndexAsync().ConfigureAwait(false);
        if (!index.ById.TryGetValue(id, out var entry))
            return null;

        var summary = entry.Summary;
        return new Song
        {
            Id = summary.Id,
            Title = summary.Title,
            Scale = summary.Scale,
            Content = entry.Content,
            CategoryId = summary.CategoryId,
            Category = summary.Category
        };
    }

    /// <summary>
    /// The in-memory index, read from the database once, in the background
    /// (the first call waits for it; the next ones get it instantly).
    /// </summary>
    private async Task<SongIndex> GetIndexAsync()
    {
        var index = _index;
        if (index != null)
            return index;

        await _indexLock.WaitAsync().ConfigureAwait(false);
        try
        {
            index = _index;
            if (index != null)
                return index;

            index = await Task.Run(LoadIndexAsync).ConfigureAwait(false);
            _index = index;
        }
        finally
        {
            _indexLock.Release();
        }

        // Prepare the lyrics search texts in the background, so the first
        // "Caută și în versuri" search is fast too.
        var defaultOptions = new SearchOptions { SearchInLyrics = true };
        _ = Task.Run(() =>
        {
            foreach (var entry in index.Entries)
                entry.GetSearchText(defaultOptions);
        });

        return index;
    }

    private async Task<SongIndex> LoadIndexAsync()
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        var categories = new List<SongCategory>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT Id, Title, Icon
                FROM SongCategories
                ORDER BY CAST(Id AS INTEGER), Id;
                """;

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                categories.Add(new SongCategory
                {
                    Id = reader.GetString(0),
                    Title = reader.GetString(1),
                    Icon = reader.GetString(2)
                });
            }
        }

        var categoryLookup = categories.ToDictionary(category => category.Id, StringComparer.Ordinal);
        var entries = new List<SongIndexEntry>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, Title, Scale, Content, CategoryId FROM Songs;";

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                var categoryId = reader.GetString(4);
                if (!categoryLookup.TryGetValue(categoryId, out var category))
                {
                    category = new SongCategory { Id = categoryId, Title = string.Empty, Icon = Icons.Material.Filled.Category };
                    categoryLookup[categoryId] = category;
                }

                var summary = new Song
                {
                    Id = reader.GetString(0),
                    Title = reader.GetString(1),
                    Scale = reader.GetString(2),
                    Content = null,
                    CategoryId = categoryId,
                    Category = category
                };

                entries.Add(new SongIndexEntry(summary, reader.IsDBNull(3) ? null : reader.GetString(3)));
            }
        }

        _favorites.Clear();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT SongId FROM Favorites;";

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
                _favorites[reader.GetString(0)] = 0;
        }

        // Alphabetical order by the Romanian rules (not possible with SQLite's own collation).
        entries.Sort((first, second) => SongTitleComparer.Instance.Compare(first.Summary.Title, second.Summary.Title));

        return new SongIndex(categories, entries);
    }

    /// <summary>The songs or categories changed in the database: read the index again next time.</summary>
    private void InvalidateIndex()
    {
        _index = null;
    }

    public async Task SaveSongsToDatabaseAsync(IEnumerable<Song> songs)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();

        foreach (var song in songs)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT OR REPLACE INTO Songs (Id, Title, Scale, Content, CategoryId)
                VALUES (@Id, @Title, @Scale, @Content, @CategoryId);
                """;
            command.Parameters.AddWithValue("@Id", song.Id);
            command.Parameters.AddWithValue("@Title", song.Title);
            command.Parameters.AddWithValue("@Scale", song.Scale);
            command.Parameters.AddWithValue("@Content", (object?)song.Content ?? DBNull.Value);
            command.Parameters.AddWithValue("@CategoryId", song.CategoryId);
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        await transaction.CommitAsync().ConfigureAwait(false);

        InvalidateIndex();
    }

    public async Task SaveCategoriesToDatabaseAsync(IEnumerable<SongCategory> categories)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();

        foreach (var category in categories)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT OR REPLACE INTO SongCategories (Id, Title, Icon)
                VALUES (@Id, @Title, @Icon);
                """;
            command.Parameters.AddWithValue("@Id", category.Id);
            command.Parameters.AddWithValue("@Title", category.Title);
            command.Parameters.AddWithValue("@Icon", category.Icon);
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        await transaction.CommitAsync().ConfigureAwait(false);

        InvalidateIndex();
    }

    public async Task UpdateSongInDatabaseAsync(Song song)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE Songs
            SET Title = @Title,
                Scale = @Scale,
                Content = @Content,
                CategoryId = @CategoryId
            WHERE Id = @Id;
            """;
        command.Parameters.AddWithValue("@Id", song.Id);
        command.Parameters.AddWithValue("@Title", song.Title);
        command.Parameters.AddWithValue("@Scale", song.Scale);
        command.Parameters.AddWithValue("@Content", (object?)song.Content ?? DBNull.Value);
        command.Parameters.AddWithValue("@CategoryId", song.CategoryId);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);

        InvalidateIndex();
    }

    public async Task UpdateCategoryInDatabaseAsync(SongCategory category)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE SongCategories
            SET Title = @Title,
                Icon = @Icon
            WHERE Id = @Id;
            """;
        command.Parameters.AddWithValue("@Id", category.Id);
        command.Parameters.AddWithValue("@Title", category.Title);
        command.Parameters.AddWithValue("@Icon", category.Icon);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);

        InvalidateIndex();
    }
}
