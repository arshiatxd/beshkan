namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Beshkan.Models;

public sealed class BeshkanSyncProfile
{
    [JsonPropertyName("v")] public int Version { get; set; } = 1;
    [JsonPropertyName("tm")] public int ThemeModeIndex { get; set; }
    [JsonPropertyName("c")] public List<string> Colors { get; set; } = new();
    [JsonPropertyName("lang")] public string Language { get; set; } = "fa";
    [JsonPropertyName("fs")] public double FontScale { get; set; } = 1.0;
    [JsonPropertyName("ff")] public string FontFamilyName { get; set; } = string.Empty;
    [JsonPropertyName("snd")] public bool SoundEnabled { get; set; } = true;
    [JsonPropertyName("dc")] public bool DiscordEnabled { get; set; } = true;
    [JsonPropertyName("g")] public List<string> SelectedGameIds { get; set; } = new();
    [JsonPropertyName("s")] public List<string> SelectedSocialIds { get; set; } = new();
    [JsonPropertyName("cd")] public List<string> CustomDomains { get; set; } = new();
}

public static class ProfileSyncService
{
    public const string Prefix = "BSK1:";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static BeshkanSyncProfile FromSettings(AppSettings settings, IReadOnlyList<GameEntry>? customEntries = null)
    {
        var domains = new List<string>();
        if (customEntries != null)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in customEntries)
            {
                if (!entry.IsCustom || entry.Domains == null)
                {
                    continue;
                }
                foreach (var d in entry.Domains)
                {
                    string? norm = DomainListBuilder.NormalizeDomain(d);
                    if (norm != null && seen.Add(norm))
                    {
                        domains.Add(norm);
                    }
                }
            }
        }

        return new BeshkanSyncProfile
        {
            Version = 1,
            ThemeModeIndex = settings.ThemeMode switch
            {
                ThemeMode.Dark => 1,
                ThemeMode.Custom => 2,
                _ => 0
            },
            Colors = new List<string>
            {
                settings.TitleBarHex,
                settings.MainBackgroundHex,
                settings.SidebarHex,
                settings.ControlSurfaceHex,
                settings.AccentTextHex,
                settings.HandSkinHex
            },
            Language = string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fa",
            FontScale = Math.Clamp(settings.FontScale <= 0 ? 1.0 : settings.FontScale, 0.80, 1.35),
            FontFamilyName = settings.FontFamilyName ?? string.Empty,
            SoundEnabled = settings.SoundEnabled,
            DiscordEnabled = settings.DiscordEnabled,
            SelectedGameIds = (settings.SelectedGameIds ?? new List<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            SelectedSocialIds = (settings.SelectedSocialIds ?? new List<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            CustomDomains = domains
        };
    }

    public static string ToJson(BeshkanSyncProfile profile)
    {
        return JsonSerializer.Serialize(profile, JsonOptions);
    }

    public static string EncodeCompact(BeshkanSyncProfile profile)
    {
        byte[] raw = Encoding.UTF8.GetBytes(ToJson(profile));
        using var ms = new MemoryStream();
        using (var deflate = new DeflateStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(raw, 0, raw.Length);
        }
        string b64 = Convert.ToBase64String(ms.ToArray())
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        return Prefix + b64;
    }

    public static BeshkanSyncProfile? Decode(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        string trimmed = input.Trim();
        try
        {
            string json;
            if (trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                string b64 = trimmed.Substring(Prefix.Length).Trim()
                    .Replace('-', '+')
                    .Replace('_', '/');
                switch (b64.Length % 4)
                {
                    case 2: b64 += "=="; break;
                    case 3: b64 += "="; break;
                }
                byte[] compressed = Convert.FromBase64String(b64);
                using var src = new MemoryStream(compressed);
                using var inflate = new DeflateStream(src, CompressionMode.Decompress);
                using var dst = new MemoryStream();
                inflate.CopyTo(dst);
                json = Encoding.UTF8.GetString(dst.ToArray());
            }
            else
            {
                json = trimmed;
            }

            var profile = JsonSerializer.Deserialize<BeshkanSyncProfile>(json, JsonOptions);
            if (profile == null)
            {
                return null;
            }

            profile.Language = string.Equals(profile.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fa";
            profile.FontScale = double.IsNaN(profile.FontScale) || double.IsInfinity(profile.FontScale) || profile.FontScale <= 0
                ? 1.0
                : Math.Clamp(profile.FontScale, 0.80, 1.35);
            profile.FontFamilyName ??= string.Empty;
            profile.Colors ??= new List<string>();
            profile.SelectedGameIds ??= new List<string>();
            profile.SelectedSocialIds ??= new List<string>();
            profile.CustomDomains ??= new List<string>();
            return profile;
        }
        catch
        {
            return null;
        }
    }

    public static void ApplyToSettings(BeshkanSyncProfile profile, AppSettings target)
    {
        target.ThemeMode = profile.ThemeModeIndex switch
        {
            1 => ThemeMode.Dark,
            2 => ThemeMode.Custom,
            _ => ThemeMode.Light
        };

        string ColorAt(int idx, string fallback) =>
            profile.Colors.Count > idx && ThemePalette.TryParseHex(profile.Colors[idx], out _)
                ? profile.Colors[idx]
                : fallback;

        target.TitleBarHex = ColorAt(0, target.TitleBarHex);
        target.MainBackgroundHex = ColorAt(1, target.MainBackgroundHex);
        target.SidebarHex = ColorAt(2, target.SidebarHex);
        target.ControlSurfaceHex = ColorAt(3, target.ControlSurfaceHex);
        target.AccentTextHex = ColorAt(4, target.AccentTextHex);
        target.HandSkinHex = ColorAt(5, target.HandSkinHex);
        target.Language = string.Equals(profile.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fa";
        target.FontScale = Math.Clamp(profile.FontScale <= 0 ? 1.0 : profile.FontScale, 0.80, 1.35);
        target.FontFamilyName = profile.FontFamilyName ?? string.Empty;
        target.SoundEnabled = profile.SoundEnabled;
        target.DiscordEnabled = profile.DiscordEnabled;
        target.SelectedGameIds = profile.SelectedGameIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        target.SelectedGameId = target.SelectedGameIds.FirstOrDefault() ?? string.Empty;
        target.SelectedSocialIds = profile.SelectedSocialIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
