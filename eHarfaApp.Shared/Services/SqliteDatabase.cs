using System.Data;
using eHarfaApp.Shared.DAL;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace eHarfaApp.Shared.Services;

public class SqliteDatabase(IConfiguration configuration)
{
    private const string DatabaseFileName = "eHarfaApp.db";
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private bool _isInitialized;

    public string DatabasePath =>
        configuration["Database:Path"]
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DatabaseFileName);

    public async Task EnsureCreatedAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        await _initializationLock.WaitAsync().ConfigureAwait(false);

        try
        {
            if (_isInitialized)
            {
                return;
            }

            var directoryPath = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrWhiteSpace(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            await using var connection = CreateConnection();
            await connection.OpenAsync().ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS SongCategories (
                    Id TEXT PRIMARY KEY,
                    Title TEXT NOT NULL,
                    Icon TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Songs (
                    Id TEXT PRIMARY KEY,
                    Title TEXT NOT NULL,
                    Scale TEXT NOT NULL,
                    Content TEXT,
                    CategoryId TEXT NOT NULL,
                    FOREIGN KEY(CategoryId) REFERENCES SongCategories(Id) ON DELETE RESTRICT
                );

                CREATE TABLE IF NOT EXISTS Settings (
                    Id INTEGER PRIMARY KEY CHECK (Id = 1),
                    FontSize INTEGER NOT NULL,
                    FontFamily TEXT NOT NULL,
                    ApplicationColor INTEGER NOT NULL,
                    Contact TEXT NOT NULL,
                    LastSynchronized TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS FontFamilies (
                    Name TEXT PRIMARY KEY
                );

                CREATE TABLE IF NOT EXISTS AppInfo (
                    Name TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Favorites (
                    SongId TEXT PRIMARY KEY,
                    AddedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS FavoriteLists (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    SortOrder INTEGER NOT NULL DEFAULT 0,
                    CreatedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS FavoriteListSongs (
                    ListId INTEGER NOT NULL,
                    SongId TEXT NOT NULL,
                    AddedAt TEXT NOT NULL,
                    PRIMARY KEY (ListId, SongId)
                );

                -- Favorites from older versions (one single list) move to a list
                -- named "Favoritele mele", once; the old table is then emptied.
                INSERT INTO FavoriteLists (Name, SortOrder, CreatedAt)
                SELECT 'Favoritele mele', 0, datetime('now')
                WHERE NOT EXISTS (SELECT 1 FROM FavoriteLists)
                  AND EXISTS (SELECT 1 FROM Favorites);

                INSERT OR IGNORE INTO FavoriteListSongs (ListId, SongId, AddedAt)
                SELECT (SELECT MIN(Id) FROM FavoriteLists), SongId, AddedAt
                FROM Favorites
                WHERE EXISTS (SELECT 1 FROM FavoriteLists);

                DELETE FROM Favorites
                WHERE EXISTS (SELECT 1 FROM FavoriteLists);
                """;

            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
            await SeedAsync(connection).ConfigureAwait(false);

            _isInitialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public SqliteConnection CreateConnection()
    {
        return new SqliteConnection($"Data Source={DatabasePath}");
    }

    private async Task SeedAsync(SqliteConnection connection)
    {
        await UpdateSongsAsync(connection).ConfigureAwait(false);

        if (await TableHasRowsAsync(connection, "Settings").ConfigureAwait(false) == false)
        {
            var settings = SeedData.CreateDefaultSettings(GetContact());

            await using var insertSettings = connection.CreateCommand();
            insertSettings.CommandText =
                """
                INSERT INTO Settings (Id, FontSize, FontFamily, ApplicationColor, Contact, LastSynchronized)
                VALUES (1, @FontSize, @FontFamily, @ApplicationColor, @Contact, @LastSynchronized);
                """;
            insertSettings.Parameters.AddWithValue("@FontSize", settings.FontSize);
            insertSettings.Parameters.AddWithValue("@FontFamily", settings.FontFamily);
            insertSettings.Parameters.AddWithValue("@ApplicationColor", (int)settings.ApplicationColor);
            insertSettings.Parameters.AddWithValue("@Contact", settings.Contact);
            insertSettings.Parameters.AddWithValue("@LastSynchronized", settings.LastSynchronized.ToString("O"));
            await insertSettings.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        foreach (var fontFamily in SeedData.CreateFontFamilies())
        {
            await using var insertFont = connection.CreateCommand();
            insertFont.CommandText =
                """
                INSERT OR IGNORE INTO FontFamilies (Name)
                VALUES (@Name);
                """;
            insertFont.Parameters.AddWithValue("@Name", fontFamily);
            await insertFont.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Writes the songs and categories packed in the app, the first time and again after an
    /// update of the app that changed them. All in one transaction: an interrupted update
    /// leaves the old songs in place and is done at the next start.
    /// </summary>
    private static async Task UpdateSongsAsync(SqliteConnection connection)
    {
        var version = SeedData.GetSongsVersion();
        if (await ReadInstalledSongsVersionAsync(connection).ConfigureAwait(false) == version)
            return;

        var oldSongs = await ReadSongKeysAsync(connection).ConfigureAwait(false);
        var newSongs = SeedData.ImportInitialSongs();

        await using var transaction = connection.BeginTransaction();

        await ExecuteAsync(connection, transaction, "DELETE FROM Songs;").ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, "DELETE FROM SongCategories;").ConfigureAwait(false);

        foreach (var category in SeedData.CreateCategories())
        {
            await ExecuteAsync(connection, transaction,
                "INSERT INTO SongCategories (Id, Title, Icon) VALUES (@Id, @Title, @Icon);",
                ("@Id", category.Id), ("@Title", category.Title), ("@Icon", category.Icon)).ConfigureAwait(false);
        }

        foreach (var song in newSongs)
        {
            await InsertOrReplaceSongAsync(connection, song, transaction).ConfigureAwait(false);
        }

        await MoveFavoritesAsync(connection, transaction, oldSongs, newSongs).ConfigureAwait(false);

        await ExecuteAsync(connection, transaction,
            "INSERT OR REPLACE INTO AppInfo (Name, Value) VALUES ('SongsVersion', @Version);",
            ("@Version", version)).ConfigureAwait(false);

        await transaction.CommitAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// The id of a song is its place in the songs file, so it changes when songs are added or
    /// removed before it. The favorites follow the song, found by its title, category and lyrics.
    /// </summary>
    private static async Task MoveFavoritesAsync(
        SqliteConnection connection, SqliteTransaction transaction,
        Dictionary<string, SongKey> oldSongs, List<Song> newSongs)
    {
        var newKeys = newSongs.ToDictionary(song => song.Id, SongKey.From, StringComparer.Ordinal);
        var newIdsByTitle = newKeys.ToLookup(pair => pair.Value.Title, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

        var favorites = new List<(long ListId, string SongId, string AddedAt)>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT ListId, SongId, AddedAt FROM FavoriteListSongs;";
            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
                favorites.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2)));
        }

        var moved = favorites
            .Select(favorite => (favorite.ListId, favorite.SongId, favorite.AddedAt, NewId: FindNewId(favorite.SongId)))
            .Where(favorite => favorite.NewId != favorite.SongId)
            .ToList();

        // First all the old places are freed, then the new ones are taken (ids can swap).
        foreach (var favorite in moved)
        {
            await ExecuteAsync(connection, transaction,
                "DELETE FROM FavoriteListSongs WHERE ListId = @ListId AND SongId = @SongId;",
                ("@ListId", favorite.ListId), ("@SongId", favorite.SongId)).ConfigureAwait(false);
        }

        foreach (var favorite in moved)
        {
            await ExecuteAsync(connection, transaction,
                "INSERT OR IGNORE INTO FavoriteListSongs (ListId, SongId, AddedAt) VALUES (@ListId, @SongId, @AddedAt);",
                ("@ListId", favorite.ListId), ("@SongId", favorite.NewId), ("@AddedAt", favorite.AddedAt)).ConfigureAwait(false);
        }

        string FindNewId(string oldId)
        {
            if (!oldSongs.TryGetValue(oldId, out var old))
                return oldId;

            // The best match among the songs with the same title; with equal matches, the same id.
            var best = newIdsByTitle[old.Title]
                .Select(id => (Id: id, Key: newKeys[id]))
                .OrderByDescending(match => match.Key.Content == old.Content)
                .ThenByDescending(match => match.Key.CategoryId == old.CategoryId)
                .ThenByDescending(match => match.Id == oldId)
                .Select(match => match.Id)
                .FirstOrDefault();
            if (best is not null)
                return best;

            // The title was corrected: the song with the same lyrics.
            if (!string.IsNullOrWhiteSpace(old.Content)
                && newKeys.FirstOrDefault(pair => pair.Value.Content == old.Content).Key is { } sameLyrics)
                return sameLyrics;

            return oldId;
        }
    }

    private sealed record SongKey(string Title, string CategoryId, string Content)
    {
        public static SongKey From(Song song) => new(song.Title.Trim(), song.CategoryId, (song.Content ?? string.Empty).Trim());
    }

    private static async Task<Dictionary<string, SongKey>> ReadSongKeysAsync(SqliteConnection connection)
    {
        var keys = new Dictionary<string, SongKey>(StringComparer.Ordinal);

        // Needed only for the songs in the favorite lists.
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT Id, Title, CategoryId, Content
            FROM Songs
            WHERE Id IN (SELECT SongId FROM FavoriteListSongs);
            """;
        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            keys[reader.GetString(0)] = SongKey.From(new Song
            {
                Title = reader.GetString(1),
                CategoryId = reader.GetString(2),
                Content = reader.IsDBNull(3) ? null : reader.GetString(3)
            });
        }

        return keys;
    }

    private static async Task<string?> ReadInstalledSongsVersionAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM AppInfo WHERE Name = 'SongsVersion';";
        return await command.ExecuteScalarAsync().ConfigureAwait(false) as string;
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection, SqliteTransaction transaction, string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private string GetContact()
    {
        return configuration.GetSection("EmailContact")["EmailContact"]
               ?? configuration["EmailContact"]
               ?? "test@ccc.com";
    }

    private static async Task<bool> TableHasRowsAsync(SqliteConnection connection, string tableName)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT EXISTS(SELECT 1 FROM {tableName} LIMIT 1);";

        var result = await command.ExecuteScalarAsync().ConfigureAwait(false);
        return result is long count && count == 1;
    }

    private static async Task InsertOrReplaceSongAsync(
        SqliteConnection connection, Song song, SqliteTransaction? transaction = null)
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
}
