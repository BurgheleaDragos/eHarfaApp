using System.Globalization;
using System.Text;

namespace eHarfaApp.Shared.Helper;

/// <summary>
/// Normalizes text for searching: lower case, punctuation and symbols replaced
/// by spaces (so "slavesc pe domnul pacea mea" finds "Slăvesc pe Domnul, pacea
/// mea!") and every run of whitespace (spaces, tabs, line breaks) collapsed into
/// a single space, so a phrase is found even when it is split on two lines.
/// </summary>
public static class TextNormalizer
{
    /// <summary>
    /// Normalizes the text and removes the diacritics
    /// (ă, â, î, ș, ț etc. become a, a, i, s, t).
    /// </summary>
    public static string Normalize(string? text) => Normalize(text, removeDiacritics: true);

    /// <summary>
    /// Normalizes the text but keeps the diacritics, so "tara" does not match "țara".
    /// The old cedilla letters (ş, ţ) are treated as the correct comma letters (ș, ț).
    /// </summary>
    public static string NormalizeKeepDiacritics(string? text) => Normalize(text, removeDiacritics: false);

    private static string Normalize(string? text, bool removeDiacritics)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var decomposed = ReplaceCedillaLetters(text).Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var previousWasSpace = true;

        foreach (var character in decomposed)
        {
            if (char.IsWhiteSpace(character) || char.IsPunctuation(character) || char.IsSymbol(character))
            {
                if (!previousWasSpace)
                    builder.Append(' ');

                previousWasSpace = true;
                continue;
            }

            if (removeDiacritics && CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(char.ToLowerInvariant(character));
            previousWasSpace = false;
        }

        if (builder.Length > 0 && builder[^1] == ' ')
            builder.Length--;

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string ReplaceCedillaLetters(string text)
    {
        return text
            .Replace('ş', 'ș')
            .Replace('Ş', 'Ș')
            .Replace('ţ', 'ț')
            .Replace('Ţ', 'Ț');
    }

    /// <summary>
    /// Escapes the LIKE wildcards so user input is matched literally (used with ESCAPE '\').
    /// </summary>
    public static string EscapeLikePattern(string value)
    {
        return value
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");
    }
}
