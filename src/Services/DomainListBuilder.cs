namespace Beshkan.Services;

using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Beshkan.Models;

public static partial class DomainListBuilder
{
    [GeneratedRegex(@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)+$")]
    private static partial Regex DomainRegex();

    private static readonly IdnMapping SharedIdnMapping = new();

    public static string? NormalizeDomain(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string value = raw.Trim();
        if (value.Any(char.IsWhiteSpace))
        {
            return null;
        }

        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            value = value["https://".Length..];
        }
        else if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            value = value["http://".Length..];
        }
        else if (value.StartsWith("//", StringComparison.Ordinal))
        {
            value = value["//".Length..];
        }

        int pathIndex = value.IndexOfAny(new[] { '/', '?', '#' });
        if (pathIndex >= 0)
        {
            value = value[..pathIndex];
        }

        int colonIndex = value.IndexOf(':');
        if (colonIndex >= 0)
        {
            string portPart = value[(colonIndex + 1)..];
            if (!int.TryParse(portPart, out int port) || port <= 0 || port > 65535)
            {
                return null;
            }
            value = value[..colonIndex];
        }

        if (value.StartsWith("*.", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        value = value.TrimEnd('.');

        if (value.Length == 0 || value.Length > 253)
        {
            return null;
        }

        try
        {
            value = SharedIdnMapping.GetAscii(value);
        }
        catch
        {
            return null;
        }

        value = value.ToLowerInvariant();

        if (value.Length > 253 || !DomainRegex().IsMatch(value))
        {
            return null;
        }

        return value;
    }

    public static (List<string> Valid, List<string> Rejected) ParseDomainList(string? rawInput)
    {
        var valid = new List<string>();
        var rejected = new List<string>();

        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return (valid, rejected);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tokens = rawInput.Split(new[] { ',', ';', '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var token in tokens)
        {
            string? normalized = NormalizeDomain(token);
            if (normalized != null)
            {
                if (seen.Add(normalized))
                {
                    valid.Add(normalized);
                }
            }
            else
            {
                rejected.Add(token);
            }
        }

        return (valid, rejected);
    }

    public static IReadOnlyList<string> BuildActiveDomains(string discordListPath, bool discordEnabled, GameEntry? selectedGame) =>
        BuildActiveDomains(discordListPath, discordEnabled, selectedGame, null);

    public static IReadOnlyList<string> BuildActiveDomains(
        string discordListPath,
        bool discordEnabled,
        GameEntry? selectedGame,
        IEnumerable<GameEntry>? selectedSocialApps) =>
        BuildActiveDomains(
            discordListPath,
            discordEnabled,
            selectedGame != null ? new[] { selectedGame } : null,
            selectedSocialApps);

    public static IReadOnlyList<string> BuildActiveDomains(
        string discordListPath,
        bool discordEnabled,
        IEnumerable<GameEntry>? selectedGames,
        IEnumerable<GameEntry>? selectedSocialApps)
    {
        bool hasSelectedGames = false;
        if (selectedGames != null)
        {
            foreach (var game in selectedGames)
            {
                if (game != null)
                {
                    hasSelectedGames = true;
                    break;
                }
            }
        }

        bool hasSelectedSocial = false;
        if (selectedSocialApps != null)
        {
            foreach (var app in selectedSocialApps)
            {
                if (app != null)
                {
                    hasSelectedSocial = true;
                    break;
                }
            }
        }

        if (!discordEnabled && !hasSelectedGames && !hasSelectedSocial)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddDomain(string? raw)
        {
            string? normalized = NormalizeDomain(raw);
            if (normalized != null && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        if (discordEnabled && File.Exists(discordListPath))
        {
            var lines = File.ReadAllLines(discordListPath);
            foreach (var line in lines)
            {
                AddDomain(line);
            }
        }

        if (selectedGames != null)
        {
            foreach (var selectedGame in selectedGames)
            {
                if (selectedGame?.Domains == null)
                {
                    continue;
                }

                foreach (var domain in selectedGame.Domains)
                {
                    AddDomain(domain);
                }
            }
        }

        if (selectedSocialApps != null)
        {
            foreach (var socialApp in selectedSocialApps)
            {
                if (socialApp?.Domains == null)
                {
                    continue;
                }

                foreach (var domain in socialApp.Domains)
                {
                    AddDomain(domain);
                }
            }
        }

        return result;
    }

    public static string WriteActiveList(string coreDir, IReadOnlyList<string>? domains)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(coreDir);

        if (!Directory.Exists(coreDir))
        {
            Directory.CreateDirectory(coreDir);
        }

        string targetPath = Path.Combine(coreDir, "active-list.txt");
        var sb = new StringBuilder();
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (domains != null)
        {
            foreach (var rawDomain in domains)
            {
                string? domain = NormalizeDomain(rawDomain);
                if (string.IsNullOrWhiteSpace(domain))
                {
                    continue;
                }

                if (written.Add(domain))
                {
                    sb.Append(domain);
                    sb.Append('\n');
                }

                if (!domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && domain.Count(c => c == '.') == 1)
                {
                    string wwwVariant = "www." + domain;
                    if (written.Add(wwwVariant))
                    {
                        sb.Append(wwwVariant);
                        sb.Append('\n');
                    }
                }
            }
        }

        File.WriteAllText(targetPath, sb.ToString(), new UTF8Encoding(false));
        return targetPath;
    }

    public static string BuildPacScript(IReadOnlyList<string> domains)
    {
        var validDomains = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (domains != null)
        {
            foreach (var domain in domains)
            {
                string? normalized = NormalizeDomain(domain);
                if (normalized != null && seen.Add(normalized))
                {
                    validDomains.Add(normalized);
                }
            }
        }

        var sb = new StringBuilder();
        sb.Append("function FindProxyForURL(url, host) {\n");
        sb.Append("  var h = host.toLowerCase();\n");
        sb.Append("  var domains = [\n");
        for (int i = 0; i < validDomains.Count; i++)
        {
            sb.Append("    \"").Append(validDomains[i]).Append('\"');
            if (i < validDomains.Count - 1)
            {
                sb.Append(',');
            }
            sb.Append('\n');
        }
        sb.Append("  ];\n");
        sb.Append("  for (var i = 0; i < domains.length; i++) {\n");
        sb.Append("    var d = domains[i];\n");
        sb.Append("    if (h === d || dnsDomainIs(h, \".\" + d)) {\n");
        sb.Append("      return \"PROXY 127.0.0.1:1080; SOCKS5 127.0.0.1:1080; DIRECT\";\n");
        sb.Append("    }\n");
        sb.Append("  }\n");
        sb.Append("  return \"DIRECT\";\n");
        sb.Append("}\n");

        return sb.ToString();
    }
}
