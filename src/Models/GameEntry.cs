namespace Beshkan.Models;

public sealed class GameEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string InstallDirectory { get; set; } = string.Empty;
    public List<string> Domains { get; set; } = new();
    public bool IsInstalled { get; set; }
    public bool IsCustom { get; set; }
    public bool IsPresetImported { get; set; }
    public string IconKey { get; set; } = string.Empty;
}

public sealed record GamePreset(
    string Id,
    string Name,
    string IconKey,
    IReadOnlyList<string> ExecutableNames,
    IReadOnlyList<string> FolderHints,
    IReadOnlyList<string> Domains,
    IReadOnlyList<string>? SteamAppIds = null
);

public sealed record QuickPlatformProfile(
    string Id,
    string Label,
    IReadOnlyList<string> Domains
);
