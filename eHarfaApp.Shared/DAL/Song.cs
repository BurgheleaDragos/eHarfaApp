namespace eHarfaApp.Shared.DAL;

public class Song
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Scale { get; set; } = string.Empty;
    public string? Content { get; set; }
    public string CategoryId { get; set; } = string.Empty;
    public SongCategory Category { get; set; } = new();
}