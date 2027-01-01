namespace GameSubTR.Models;

public sealed class AppSettings
{
    public double FontSize { get; set; } = 26;
    public double BackgroundOpacity { get; set; } = 0.65;
    public bool ShowEnglish { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
