namespace ClaudeCodeUI.Models;

public class AppSettings
{
    public string ClaudePath { get; set; } = "claude";
    public string DefaultWorkingDirectory { get; set; } = "";
    public int FontSize { get; set; } = 14;
    public string Theme { get; set; } = "Dark";
    public double WindowLeft { get; set; } = 100;
    public double WindowTop { get; set; } = 100;
    public double WindowWidth { get; set; } = 1200;
    public double WindowHeight { get; set; } = 800;
    public bool IsAuthenticated { get; set; } = false;
    public string SelectedModel { get; set; } = "";
    public string Language { get; set; } = "ko";       // ko / en
    public string FontFamily { get; set; } = "Consolas";
}
