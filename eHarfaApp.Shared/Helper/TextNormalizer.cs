using System.Globalization;
using System.Text;

namespace eHarfaApp.Shared.Helper;

/// <summary>
/// Normalizes text for searching: lower case and without diacritics
/// (ă, â, î, ș/ş, ț/ţ etc. become a, a, i, s, t).
/// </summary>
public static class TextNormalizer
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(char.ToLowerInvariant(character));
        }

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
