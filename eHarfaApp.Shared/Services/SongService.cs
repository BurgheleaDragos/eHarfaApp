using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Helper;
using Microsoft.Data.Sqlite;
using MudBlazor;

namespace eHarfaApp.Shared.Services;

public class SongService(SqliteDatabase sqliteDatabase) : ISongService
{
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
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);
        connection.CreateFunction<string?, string>("normalize_text", TextNormalizer.Normalize, isDeterministic: true);
        connection.CreateFunction<string?, string>("normalize_text_with_diacritics", TextNormalizer.NormalizeKeepDiacritics, isDeterministic: true);

        var categories = await GetCategoriesFromDatabaseAsync().ConfigureAwait(false);
        var categoryLookup = categories.ToDictionary(category => category.Id, StringComparer.OrdinalIgnoreCase);
        var songs = new List<Song>();

        await using var command = connection.CreateCommand();
        command.CommandText = BuildSongSummariesQuery(command, categoryId, searchTerm, options ?? new SearchOptions(), favoritesOnly);

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            var songCategoryId = reader.GetString(reader.GetOrdinal("CategoryId"));
            if (!categoryLookup.TryGetValue(songCategoryId, out var category))
            {
                category = new SongCategory { Id = songCategoryId, Title = string.Empty, Icon = Icons.Material.Filled.Category };
                categoryLookup[songCategoryId] = category;
            }

            songs.Add(new Song
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Title = reader.GetString(reader.GetOrdinal("Title")),
                Scale = reader.GetString(reader.GetOrdinal("Scale")),
                Content = null,
                CategoryId = songCategoryId,
                Category = category
            });
        }

        // Alphabetical order by the Romanian rules (not possible with SQLite's own collation).
        songs.Sort((first, second) => SongTitleComparer.Instance.Compare(first.Title, second.Title));
        return songs;
    }

    /// <summary>
    /// Builds the query for the songs of a category, optionally filtered by a
    /// search text. The search looks only in the title, or also in the whole text
    /// of the song (<see cref="SearchOptions.SearchInLyrics"/>). The results are
    /// sorted alphabetically afterwards, in C#.
    /// With <see cref="SearchOptions.IgnoreWordOrder"/> every word must appear
    /// (in any order), otherwise the exact phrase must appear.
    /// </summary>
    private static string BuildSongSummariesQuery(SqliteCommand command, string? categoryId, string? searchTerm, SearchOptions options, bool favoritesOnly)
    {
        // A null category means "all the songs".
        command.Parameters.AddWithValue("@CategoryId", (object?)categoryId ?? DBNull.Value);
        command.Parameters.AddWithValue("@FavoritesOnly", favoritesOnly ? 1 : 0);

        // Both names are fixed SQL functions registered on the connection (never user input).
        var normalizeFunction = options.WithDiacritics ? "normalize_text_with_diacritics" : "normalize_text";
        // Fixed SQL expression: only the title, or the title and the whole text of the song.
        var searchedText = options.SearchInLyrics ? "Title || ' ' || COALESCE(Content, '')" : "Title";
        var search = options.WithDiacritics
            ? TextNormalizer.NormalizeKeepDiacritics(searchTerm)
            : TextNormalizer.Normalize(searchTerm);
        if (search.Length == 0)
        {
            return
                """
                SELECT Id, Title, Scale, CategoryId
                FROM Songs
                WHERE (@CategoryId IS NULL OR CategoryId = @CategoryId)
                  AND (@FavoritesOnly = 0 OR Id IN (SELECT SongId FROM Favorites));
                """;
        }

        var terms = options.IgnoreWordOrder
            ? search.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray()
            : new[] { search };

        var conditions = new List<string>(terms.Length);
        for (var index = 0; index < terms.Length; index++)
        {
            var parameterName = $"@Search{index}";
            command.Parameters.AddWithValue(parameterName, $"%{TextNormalizer.EscapeLikePattern(terms[index])}%");
            conditions.Add($"SearchText LIKE {parameterName} ESCAPE '\\'");
        }

        // MATERIALIZED makes SQLite normalize the text of every song only once.
        return
            $"""
            WITH CategorySongs AS MATERIALIZED (
                SELECT Id, Title, Scale, CategoryId,
                       {normalizeFunction}({searchedText}) AS SearchText
                FROM Songs
                WHERE (@CategoryId IS NULL OR CategoryId = @CategoryId)
                  AND (@FavoritesOnly = 0 OR Id IN (SELECT SongId FROM Favorites))
            )
            SELECT Id, Title, Scale, CategoryId
            FROM CategorySongs
            WHERE {string.Join(" AND ", conditions)};
            """;
    }

    public async Task<bool> IsFavoriteAsync(string songId)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM Favorites WHERE SongId = @SongId);";
        command.Parameters.AddWithValue("@SongId", songId);

        var result = await command.ExecuteScalarAsync().ConfigureAwait(false);
        return result is long exists && exists == 1;
    }

    public async Task SetFavoriteAsync(string songId, bool isFavorite)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        if (isFavorite)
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

    public async Task<List<SongCategory>> GetCategoriesFromDatabaseAsync()
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        var categories = new List<SongCategory>();

        await using var command = connection.CreateCommand();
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
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Title = reader.GetString(reader.GetOrdinal("Title")),
                Icon = reader.GetString(reader.GetOrdinal("Icon"))
            });
        }

        return categories;
    }

    public async Task<Song?> GetSongByIdFromDatabaseAsync(string id)
    {
        await sqliteDatabase.EnsureCreatedAsync().ConfigureAwait(false);

        await using var connection = sqliteDatabase.CreateConnection();
        await connection.OpenAsync().ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT s.Id, s.Title, s.Scale, s.Content, s.CategoryId, c.Title AS CategoryTitle, c.Icon
            FROM Songs s
            INNER JOIN SongCategories c ON c.Id = s.CategoryId
            WHERE s.Id = @Id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@Id", id);

        await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
        if (await reader.ReadAsync().ConfigureAwait(false) == false)
        {
            return null;
        }

        return new Song
        {
            Id = reader.GetString(reader.GetOrdinal("Id")),
            Title = reader.GetString(reader.GetOrdinal("Title")),
            Scale = reader.GetString(reader.GetOrdinal("Scale")),
            Content = reader.IsDBNull(reader.GetOrdinal("Content"))
                ? null
                : reader.GetString(reader.GetOrdinal("Content")),
            CategoryId = reader.GetString(reader.GetOrdinal("CategoryId")),
            Category = new SongCategory
            {
                Id = reader.GetString(reader.GetOrdinal("CategoryId")),
                Title = reader.GetString(reader.GetOrdinal("CategoryTitle")),
                Icon = reader.GetString(reader.GetOrdinal("Icon"))
            }
        };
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
    }
}
