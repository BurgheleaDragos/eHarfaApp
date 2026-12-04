using System.Globalization;

namespace eHarfaApp.Shared.Helper;

/// <summary>
/// Sorts song titles alphabetically by the Romanian rules (Ă after A, Â after Ă,
/// Î after I, Ș after S, Ț after T), ignoring the letter case and any quotes or
/// punctuation at the start of the title.
/// </summary>
public sealed class SongTitleComparer : IComparer<string?>
{
    public static readonly SongTitleComparer Instance = new();

    private static readonly CompareInfo RomanianCompareInfo = GetRomanianCompareInfo();

    public int Compare(string? x, string? y)
    {
        var result = RomanianCompareInfo.Compare(GetSortKey(x), GetSortKey(y), CompareOptions.IgnoreCase);
        return result != 0 ? result : string.CompareOrdinal(x, y);
    }

    private static string GetSortKey(string? title)
    {
        if (string.IsNullOrEmpty(title))
            return string.Empty;

        var start = 0;
        while (start < title.Length && !char.IsLetterOrDigit(title[start]))
            start++;

        return title[start..];
    }

    private static CompareInfo GetRomanianCompareInfo()
    {
        try
        {
            return CultureInfo.GetCultureInfo("ro-RO").CompareInfo;
        }
        catch (CultureNotFoundException)
        {
            // Globalization-invariant environments: fall back to the invariant order.
            return CultureInfo.InvariantCulture.CompareInfo;
        }
    }
}
