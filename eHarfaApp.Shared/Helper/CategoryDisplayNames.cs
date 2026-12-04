using eHarfaApp.Shared.DAL;

namespace eHarfaApp.Shared.Helper;

/// <summary>
/// Short category names shown in the app (from the eHarfa specification). The
/// full titles stay in the database, because the initial songs file uses them
/// to match the songs with their category.
/// </summary>
public static class CategoryDisplayNames
{
    private static readonly Dictionary<string, string> ShortNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1"] = "Anul nou și trecerea timpului",
        ["2"] = "Binecuvântarea copiilor",
        ["3"] = "Botezul în apă și venirea la pocăință",
        ["4"] = "Căsătorie",
        ["5"] = "Cină și suferințele Domnului Isus",
        ["6"] = "Stăruință după Duhul Sfânt",
        ["7"] = "Evanghelizare",
        ["8"] = "Mângâiere și îmbărbătare",
        ["9"] = "Îndemn la veghere și pocăință",
        ["10"] = "Înmormântare",
        ["11"] = "Învierea și înălțarea Domnului",
        ["12"] = "Laudă, mulțumire și bucurie",
        ["13"] = "Nașterea Domnului",
        ["14"] = "Predarea în slujba lui Dumnezeu",
        ["15"] = "Revenirea Domnului și Patria cerească",
        ["16"] = "Timpul de rugăciune",
    };

    /// <summary>Short name, e.g. "Anul nou și trecerea timpului".</summary>
    public static string GetName(SongCategory category)
    {
        return ShortNames.TryGetValue(category.Id, out var name) ? name : category.Title;
    }

    /// <summary>Short name with its number in front, e.g. "1. Anul nou și trecerea timpului".</summary>
    public static string GetNumberedName(SongCategory category)
    {
        return int.TryParse(category.Id, out _)
            ? $"{category.Id}. {GetName(category)}"
            : GetName(category);
    }
}
