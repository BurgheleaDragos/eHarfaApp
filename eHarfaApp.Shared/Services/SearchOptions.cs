namespace eHarfaApp.Shared.Services;

/// <summary>
/// Options of the advanced search. Registered as a scoped service, so the
/// selected options are kept while the app is open (also when the user opens
/// a song and comes back to the list).
/// </summary>
public sealed class SearchOptions
{
    /// <summary>
    /// When false (default, "normal" search) only the song titles are searched.
    /// When true ("advanced" search) the whole text of the songs is searched too.
    /// </summary>
    public bool SearchInLyrics { get; set; }

    /// <summary>
    /// When true, the diacritics must match ("tara" does not find "țara").
    /// By default the search ignores the diacritics.
    /// </summary>
    public bool WithDiacritics { get; set; }

    /// <summary>
    /// When true (default), every word of the search must appear in the song,
    /// in any order ("anii zboara" finds "zboară anii"). When false, the exact
    /// phrase is searched.
    /// </summary>
    public bool IgnoreWordOrder { get; set; } = true;
}
