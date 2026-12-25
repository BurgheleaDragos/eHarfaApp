namespace eHarfaApp.Shared.DAL;

/// <summary>
/// A list of favorite songs made by the user, e.g. "Slujire Suceava" for a rehearsal.
/// A song can be in several lists.
/// </summary>
public class FavoriteList
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SongCount { get; set; }
}
