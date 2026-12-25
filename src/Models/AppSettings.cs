namespace Beshkan.Models;

public enum ThemeMode
{
    Light,
    Dark,
    Custom
}

public sealed class ProxyConfigEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ProtocolLabel { get; set; } = string.Empty;
    public string UriOrJson { get; set; } = string.Empty;
    public long? PingMs { get; set; }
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
    public bool CustomProxyEnabled { get; set; }
    public bool ProxyAutoSwitch { get; set; }
    public string ActiveProxyId { get; set; } = string.Empty;
    public List<ProxyConfigEntry> ProxyConfigs { get; set; } = new();
    public string SelectedIspId { get; set; } = "auto";
    public bool SmartHybridTunnelEnabled { get; set; } = true;
    public bool AutoFailoverToTunnel { get; set; } = true;
    public bool PublicFallbackEnabled { get; set; } = true;
    public string WarpAccountAJson { get; set; } = string.Empty;
    public string WarpAccountBJson { get; set; } = string.Empty;
    public Dictionary<string, string> WarpEndpointsByIsp { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> RouteBookByIsp { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public AppSettings ShallowClone() => (AppSettings)MemberwiseClone();
}
