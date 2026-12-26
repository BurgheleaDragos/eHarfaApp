using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Helper;
using MudBlazor;

namespace eHarfaApp.Shared.Services;

public class SongService(SqliteDatabase sqliteDatabase) : ISongService
{
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private readonly SemaphoreSlim _favoriteWriteLock = new(1, 1);

    // The user's favorite lists, kept in memory (read once with the index), so the
    // Favorite page and the song page never wait for the database. Guarded by _listsGate.
    private readonly object _listsGate = new();
    private readonly Dictionary<int, FavoriteListState> _lists = new();

    private sealed class FavoriteListState(string name, int sortOrder)
    {
        public string Name { get; set; } = name;
        public int SortOrder { get; } = sortOrder;
        public HashSet<string> SongIds { get; } = new(StringComparer.Ordinal);
    }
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

    public async Task<List<Song>> GetSongSummariesFromDatabaseAsync(string? categoryId, string? searchTerm, SearchOptions? options = null, bool favoritesOnly = false, int? favoriteListId = null)
    {
        var index = await GetIndexAsync().ConfigureAwait(false);
        options ??= new SearchOptions();

        // A fixed copy of the allowed songs, so the filter can run on another thread.
        HashSet<string>? allowedSongIds = null;
        if (favoriteListId is { } listId)
        {
            lock (_listsGate)
                allowedSongIds = _lists.TryGetValue(listId, out var list)
                    ? new HashSet<string>(list.SongIds, StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal);
        }
        else if (favoritesOnly)
        {
            lock (_listsGate)
                allowedSongIds = new HashSet<string>(_lists.Values.SelectMany(list => list.SongIds), StringComparer.Ordinal);
        }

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
            ? FilterSongs(index, categoryId, terms, options, allowedSongIds)
            : await Task.Run(() => FilterSongs(index, categoryId, terms, options, allowedSongIds)).ConfigureAwait(false);
    }

    /// <summary>
    /// The songs of a category (or all), optionally only the allowed ones (a favorite
    /// list), that contain every search term. The index is already sorted alphabetically.
    /// </summary>
    private static List<Song> FilterSongs(SongIndex index, string? categoryId, string[] terms, SearchOptions options, HashSet<string>? allowedSongIds)
    {
        var songs = new List<Song>();

        foreach (var entry in index.Entries)
        {
            var song = entry.Summary;

            if (categoryId != null && !string.Equals(song.CategoryId, categoryId, StringComparison.Ordinal))
                continue;

            if (allowedSongIds != null && !allowedSongIds.Contains(song.Id))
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
        lock (_listsGate)
            return _lists.Values.Any(list => list.SongIds.Contains(songId));
    }

    public async Task<List<FavoriteList>> GetFavoriteListsAsync()
    {
        await GetIndexAsync().ConfigureAwait(false);
        lock (_listsGate)
        {
            return _lists
                .OrderBy(pair => pair.Value.SortOrder)
                .ThenBy(pair => pair.Key)
                .Select(pair => ToFavoriteList(pair.Key, pair.Value))
                .ToList();
        }
    }

    public async Task<FavoriteList?> GetFavoriteListAsync(int listId)
    {
        await GetIndexAsync().ConfigureAwait(false);
        lock (_listsGate)
            return _lists.TryGetValue(listId, out var list) ? ToFavoriteList(listId, list) : null;
    }

    private static FavoriteList ToFavoriteList(int id, FavoriteListState list) => new()
    {
        Id = id,
        Name = list.Name,
        SongCount = list.SongIds.Count
    };

    private static string CleanListName(string? name)
    {
        var cleaned = string.Join(' ', (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > 60)
            cleaned = cleaned[..60].TrimEnd();
        return cleaned.Length == 0 ? "Listă nouă" : cleaned;
    }

    public async Task<FavoriteList> CreateFavoriteListAsync(string name)
    {
        await GetIndexAsync().ConfigureAwait(false);
        var cleanedName = CleanListName(name);

        int sortOrder;
        lock (_listsGate)
            sortOrder = _lists.Count == 0 ? 0 : _lists.Values.Max(list => list.SortOrder) + 1;

        // The new id comes from the database, so this write is awaited (it is quick).
        var id = await RunFavoriteWriteAsync(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO FavoriteLists (Name, SortOrder, CreatedAt)
                VALUES (@Name, @SortOrder, @CreatedAt);
                SELECT last_insert_rowid();
                """;
            command.Parameters.AddWithValue("@Name", cleanedName);
            command.Parameters.AddWithValue("@SortOrder", sortOrder);
            command.Parameters.AddWithValue("@CreatedAt", DateTime.UtcNow.ToString("O"));
            return Convert.ToInt32(await command.ExecuteScalarAsync().ConfigureAwait(false));
        }).ConfigureAwait(false);

        var state = new FavoriteListState(cleanedName, sortOrder);
        lock (_listsGate)
            _lists[id] = state;

        return ToFavoriteList(id, state);
    }

    public async Task RenameFavoriteListAsync(int listId, string name)
    {
        await GetIndexAsync().ConfigureAwait(false);
        var cleanedName = CleanListName(name);

        lock (_listsGate)
        {
            if (!_lists.TryGetValue(listId, out var list))
                return;
            list.Name = cleanedName;
        }

        await RunFavoriteWriteAsync(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE FavoriteLists SET Name = @Name WHERE Id = @Id;";
            command.Parameters.AddWithValue("@Name", cleanedName);
            command.Parameters.AddWithValue("@Id", listId);
            return await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    public async Task DeleteFavoriteListAsync(int listId)
    {
        await GetIndexAsync().ConfigureAwait(false);

        lock (_listsGate)
            _lists.Remove(listId);

        await RunFavoriteWriteAsync(async connection =>
        {
            await using var transaction = connection.BeginTransaction();
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText =
                    """
                    DELETE FROM FavoriteListSongs WHERE ListId = @Id;
                    DELETE FROM FavoriteLists WHERE Id = @Id;
                    """;
                command.Parameters.AddWithValue("@Id", listId);
                await command.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            await transaction.CommitAsync().ConfigureAwait(false);
            return 0;
        }).ConfigureAwait(false);
    }

    public async Task<HashSet<int>> GetFavoriteListIdsForSongAsync(string songId)
    {
        await GetIndexAsync().ConfigureAwait(false);
        lock (_listsGate)
        {
            return _lists
                .Where(pair => pair.Value.SongIds.Contains(songId))
                .Select(pair => pair.Key)
                .ToHashSet();
        }
    }

    public async Task SetSongInFavoriteListAsync(int listId, string songId, bool inList)
    {
        await GetIndexAsync().ConfigureAwait(false);

        // The change is visible immediately; the database is updated after it.
        lock (_listsGate)
        {
            if (!_lists.TryGetValue(listId, out var list))
                return;

            if (inList)
                list.SongIds.Add(songId);
            else
                list.SongIds.Remove(songId);
        }

        await RunFavoriteWriteAsync(async connection =>
        {
            // Always the latest state, so quick add/remove taps end up correct.
            bool shouldBeInList;
            lock (_listsGate)
                shouldBeInList = _lists.TryGetValue(listId, out var current) && current.SongIds.Contains(songId);

            await using var command = connection.CreateCommand();
            command.CommandText = shouldBeInList
                ? """
                  INSERT OR IGNORE INTO FavoriteListSongs (ListId, SongId, AddedAt)
                  VALUES (@ListId, @SongId, @AddedAt);
                  """
                : "DELETE FROM FavoriteListSongs WHERE ListId = @ListId AND SongId = @SongId;";
            command.Parameters.AddWithValue("@ListId", listId);
            command.Parameters.AddWithValue("@SongId", songId);
            command.Parameters.AddWithValue("@AddedAt", DateTime.UtcNow.ToString("O"));
            return await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a favorite-lists write off the UI thread. Writes are serialized, so they
    /// reach the database in the order they were made.
    /// </summary>
    private Task<T> RunFavoriteWriteAsync<T>(Func<Microsoft.Data.Sqlite.SqliteConnection, Task<T>> write)
    {
        return Task.Run(async () =>
        {
            await _favoriteWriteLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await using var connection = sqliteDatabase.CreateConnection();
                await connection.OpenAsync().ConfigureAwait(false);
                return await write(connection).ConfigureAwait(false);
            }
            finally
            {
                _favoriteWriteLock.Release();
            }
        });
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

        var lists = new Dictionary<int, FavoriteListState>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, Name, SortOrder FROM FavoriteLists;";

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
                lists[reader.GetInt32(0)] = new FavoriteListState(reader.GetString(1), reader.GetInt32(2));
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT ListId, SongId FROM FavoriteListSongs;";

            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                if (lists.TryGetValue(reader.GetInt32(0), out var list))
                    list.SongIds.Add(reader.GetString(1));
            }
        }

        lock (_listsGate)
        {
            _lists.Clear();
            foreach (var (id, list) in lists)
                _lists[id] = list;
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
