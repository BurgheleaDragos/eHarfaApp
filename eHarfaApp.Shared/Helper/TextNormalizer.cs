using System.Globalization;
using System.Text;

namespace eHarfaApp.Shared.Helper;

/// <summary>
/// Normalizes text for searching: lower case, without diacritics
/// (ă, â, î, ș/ş, ț/ţ etc. become a, a, i, s, t) and with every run of
/// whitespace (spaces, tabs, line breaks) collapsed into a single space, so a
/// phrase is found even when it is split on two lines of a song.
/// </summary>
public static class TextNormalizer
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var previousWasSpace = true;

        foreach (var character in decomposed)
        {
            if (char.IsWhiteSpace(character))
            {
                if (!previousWasSpace)
                    builder.Append(' ');

                previousWasSpace = true;
                continue;
            }

            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(char.ToLowerInvariant(character));
            previousWasSpace = false;
        }

        if (builder.Length > 0 && builder[^1] == ' ')
            builder.Length--;

        return builder.ToString().Normalize(NormalizationForm.FormC);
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
