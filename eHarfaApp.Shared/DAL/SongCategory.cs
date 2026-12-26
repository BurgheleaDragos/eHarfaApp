namespace eHarfaApp.Shared.DAL;

public class SongCategory
{
    public SongCategory()
    {
    }

    public SongCategory(string id, string title, string icon)
    {
        Id = id;
        Title = title;
        Icon = icon;
    }

    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
}