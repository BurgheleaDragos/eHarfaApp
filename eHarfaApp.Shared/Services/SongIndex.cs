using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Helper;

namespace eHarfaApp.Shared.Services;

/// <summary>
/// All the songs and categories kept in memory, read once from the database in
/// the background. Lists, search, favorites and the song page work from here
/// instantly, without blocking the screen with database work.
/// </summary>
internal sealed class SongIndex
{
    public SongIndex(IReadOnlyList<SongCategory> categories, IReadOnlyList<SongIndexEntry> entries)
    {
        Categories = categories;
        Entries = entries;
        ById = entries.ToDictionary(entry => entry.Summary.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<SongCategory> Categories { get; }

    /// <summary>All the songs, already sorted alphabetically (Romanian rules).</summary>
    public IReadOnlyList<SongIndexEntry> Entries { get; }

    public IReadOnlyDictionary<string, SongIndexEntry> ById { get; }
}

/// <summary>A song of the index: its summary (shown in the lists), its text and its search texts.</summary>
internal sealed class SongIndexEntry(Song summary, string? content)
{
    private string? _titleText;
    private string? _titleTextWithDiacritics;
    private string? _fullText;
    private string? _fullTextWithDiacritics;

    /// <summary>Id, title, scale and category (Content is null), shared by the lists.</summary>
    public Song Summary { get; } = summary;

    public string? Content { get; } = content;

    /// <summary>
    /// The normalized text searched with these options: only the title or the
    /// title and the lyrics, with or without diacritics. Computed once, when
    /// first needed (the same normalization the search text gets).
    /// </summary>
    public string GetSearchText(SearchOptions options)
    {
        if (options.SearchInLyrics)
        {
            return options.WithDiacritics
                ? _fullTextWithDiacritics ??= TextNormalizer.NormalizeKeepDiacritics(FullSource)
                : _fullText ??= TextNormalizer.Normalize(FullSource);
        }

        return options.WithDiacritics
            ? _titleTextWithDiacritics ??= TextNormalizer.NormalizeKeepDiacritics(Summary.Title)
            : _titleText ??= TextNormalizer.Normalize(Summary.Title);
    }

    private string FullSource => $"{Summary.Title} {Content}";
}
