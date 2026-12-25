namespace Beshkan.Models;

public enum ThemeMode
{
    Light,
    Dark,
    Custom
}

public sealed class AppSettings
{
    public ThemeMode ThemeMode { get; set; } = ThemeMode.Light;
    public string TitleBarHex { get; set; } = "#0054E3";
    public string MainBackgroundHex { get; set; } = "#ECE9D8";
    public string SidebarHex { get; set; } = "#D3E5FA";
    public string ControlSurfaceHex { get; set; } = "#F7F6F0";
    public string AccentTextHex { get; set; } = "#003399";
    public string HandSkinHex { get; set; } = "#FFFFFF";
    public bool MinimizeToTray { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public bool DiscordEnabled { get; set; } = true;
    public string Language { get; set; } = "fa";
    public double FontScale { get; set; } = 1.0;
    public string FontFamilyName { get; set; } = string.Empty;
    public string SelectedGameId { get; set; } = string.Empty;
    public List<string> SelectedGameIds { get; set; } = new();
    public List<string> SelectedSocialIds { get; set; } = new();
    public string LastWorkingStrategyName { get; set; } = string.Empty;
}
