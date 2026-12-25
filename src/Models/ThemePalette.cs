namespace Beshkan.Models;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;

public sealed record ThemePreset(string Id, string Name, string EnglishName, ThemeMode Mode, ThemePalette Palette);

public sealed class ThemePalette
{
    public static readonly ThemePalette XpLight = new(
        Color.FromRgb(0x00, 0x54, 0xE3),
        Color.FromRgb(0xEC, 0xE9, 0xD8),
        Color.FromRgb(0xD3, 0xE5, 0xFA),
        Color.FromRgb(0xF7, 0xF6, 0xF0),
        Color.FromRgb(0x00, 0x33, 0x99)
    );

    public static readonly ThemePalette XpDark = new(
        Color.FromRgb(0x1E, 0x24, 0x30),
        Color.FromRgb(0x14, 0x16, 0x1B),
        Color.FromRgb(0x1B, 0x1E, 0x26),
        Color.FromRgb(0x23, 0x27, 0x32),
        Color.FromRgb(0x38, 0xBD, 0xF8)
    );

    public static readonly ThemePalette XpOlive = new(
        Color.FromRgb(0x62, 0x79, 0x3E),
        Color.FromRgb(0xEC, 0xEC, 0xD8),
        Color.FromRgb(0xDC, 0xE5, 0xC4),
        Color.FromRgb(0xF6, 0xF7, 0xEC),
        Color.FromRgb(0x4D, 0x66, 0x29)
    );

    public static readonly ThemePalette XpSilver = new(
        Color.FromRgb(0x61, 0x68, 0x7A),
        Color.FromRgb(0xE4, 0xE6, 0xEC),
        Color.FromRgb(0xD3, 0xD7, 0xE2),
        Color.FromRgb(0xF4, 0xF5, 0xF8),
        Color.FromRgb(0x33, 0x41, 0x55)
    );

    public static readonly ThemePalette XpZune = new(
        Color.FromRgb(0xD9, 0x62, 0x1C),
        Color.FromRgb(0x1C, 0x1B, 0x1E),
        Color.FromRgb(0x24, 0x21, 0x26),
        Color.FromRgb(0x2E, 0x2A, 0x30),
        Color.FromRgb(0xFF, 0x8C, 0x3B)
    );

    public static readonly ThemePalette XpEmbedded = new(
        Color.FromRgb(0x0A, 0x3D, 0x62),
        Color.FromRgb(0xE6, 0xEF, 0xF6),
        Color.FromRgb(0xC8, 0xDC, 0xEB),
        Color.FromRgb(0xF4, 0xF9, 0xFC),
        Color.FromRgb(0x07, 0x41, 0x73)
    );

    public static readonly ThemePalette Win98Classic = new(
        Color.FromRgb(0x00, 0x00, 0x80),
        Color.FromRgb(0xD4, 0xD0, 0xC8),
        Color.FromRgb(0xC2, 0xCE, 0xD0),
        Color.FromRgb(0xEA, 0xE8, 0xE1),
        Color.FromRgb(0x00, 0x66, 0x66)
    );

    public static readonly ThemePalette MidnightOcean = new(
        Color.FromRgb(0x1B, 0x3B, 0x6F),
        Color.FromRgb(0x0D, 0x15, 0x22),
        Color.FromRgb(0x14, 0x22, 0x38),
        Color.FromRgb(0x1B, 0x2D, 0x4A),
        Color.FromRgb(0x60, 0xA5, 0xFA)
    );

    public static readonly ThemePalette SynthPurple = new(
        Color.FromRgb(0x6D, 0x28, 0xD9),
        Color.FromRgb(0x17, 0x11, 0x23),
        Color.FromRgb(0x21, 0x18, 0x34),
        Color.FromRgb(0x2A, 0x1F, 0x42),
        Color.FromRgb(0xC0, 0x84, 0xFC)
    );

    public static readonly ThemePalette EmeraldDark = new(
        Color.FromRgb(0x06, 0x5F, 0x46),
        Color.FromRgb(0x0F, 0x1A, 0x17),
        Color.FromRgb(0x15, 0x25, 0x20),
        Color.FromRgb(0x1C, 0x31, 0x2A),
        Color.FromRgb(0x34, 0xD3, 0x99)
    );

    public static IReadOnlyList<ThemePreset> Presets { get; } = new[]
    {
        new ThemePreset("xp-luna", "لایت (XP Luna)", "Light (XP Luna)", ThemeMode.Light, XpLight),
        new ThemePreset("xp-royale", "دارک (XP Royale)", "Dark (XP Royale)", ThemeMode.Dark, XpDark),
        new ThemePreset("xp-olive", "زیتونی XP", "XP Olive", ThemeMode.Custom, XpOlive),
        new ThemePreset("xp-silver", "نقره‌ای XP", "XP Silver", ThemeMode.Custom, XpSilver),
        new ThemePreset("xp-embedded", "آبی یخی XP", "XP Embedded", ThemeMode.Custom, XpEmbedded),
        new ThemePreset("win98-classic", "کلاسیک 98", "Classic 98", ThemeMode.Custom, Win98Classic),
        new ThemePreset("xp-zune", "زون نارنجی", "Zune Orange", ThemeMode.Custom, XpZune),
        new ThemePreset("midnight-ocean", "اقیانوس شب", "Midnight Ocean", ThemeMode.Custom, MidnightOcean),
        new ThemePreset("synth-purple", "بنفش رترو", "Retro Purple", ThemeMode.Custom, SynthPurple),
        new ThemePreset("emerald-dark", "زمرد شب", "Emerald Dark", ThemeMode.Custom, EmeraldDark)
    };

    public Color TitleBar { get; }
    public Color MainBackground { get; }
    public Color Sidebar { get; }
    public Color ControlSurface { get; }
    public Color AccentText { get; }

    public ThemePalette(Color titleBar, Color mainBackground, Color sidebar, Color controlSurface, Color accentText)
    {
        TitleBar = titleBar;
        MainBackground = mainBackground;
        Sidebar = sidebar;
        ControlSurface = controlSurface;
        AccentText = accentText;
    }

    public static ThemePalette CreateFromSettings(AppSettings settings)
    {
        if (settings == null || settings.ThemeMode == ThemeMode.Light)
        {
            return XpLight;
        }

        if (settings.ThemeMode == ThemeMode.Dark)
        {
            return XpDark;
        }

        Color titleBar = TryParseHex(settings.TitleBarHex, out var tb) ? tb : XpLight.TitleBar;
        Color mainBg = TryParseHex(settings.MainBackgroundHex, out var mb) ? mb : XpLight.MainBackground;
        Color sidebar = TryParseHex(settings.SidebarHex, out var sb) ? sb : XpLight.Sidebar;
        Color controlSurface = TryParseHex(settings.ControlSurfaceHex, out var cs) ? cs : XpLight.ControlSurface;
        Color accentText = TryParseHex(settings.AccentTextHex, out var at) ? at : XpLight.AccentText;

        return new ThemePalette(titleBar, mainBg, sidebar, controlSurface, accentText);
    }

    public static bool TryParseHex(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        string clean = hex.Trim();
        if (clean.StartsWith('#'))
        {
            clean = clean.Substring(1);
        }

        if (clean.Length != 6)
        {
            return false;
        }

        if (byte.TryParse(clean.Substring(0, 2), NumberStyles.HexNumber, null, out byte r) &&
            byte.TryParse(clean.Substring(2, 2), NumberStyles.HexNumber, null, out byte g) &&
            byte.TryParse(clean.Substring(4, 2), NumberStyles.HexNumber, null, out byte b))
        {
            color = Color.FromRgb(r, g, b);
            return true;
        }

        return false;
    }

    public static string ToHex(Color color)
    {
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    public static Color GetContrastInk(Color background)
    {
        double r = background.R / 255.0;
        double g = background.G / 255.0;
        double b = background.B / 255.0;

        double rLinear = r <= 0.04045 ? r / 12.92 : Math.Pow((r + 0.055) / 1.055, 2.4);
        double gLinear = g <= 0.04045 ? g / 12.92 : Math.Pow((g + 0.055) / 1.055, 2.4);
        double bLinear = b <= 0.04045 ? b / 12.92 : Math.Pow((b + 0.055) / 1.055, 2.4);

        double luminance = 0.2126 * rLinear + 0.7152 * gLinear + 0.0722 * bLinear;

        return luminance > 0.179
            ? Color.FromRgb(0x11, 0x18, 0x27)
            : Color.FromRgb(0xF8, 0xFA, 0xFC);
    }

    public static Color ShiftBrightness(Color color, double delta)
    {
        byte r = (byte)Math.Clamp((int)Math.Round(color.R + 255.0 * delta), 0, 255);
        byte g = (byte)Math.Clamp((int)Math.Round(color.G + 255.0 * delta), 0, 255);
        byte b = (byte)Math.Clamp((int)Math.Round(color.B + 255.0 * delta), 0, 255);
        return Color.FromRgb(r, g, b);
    }

    public static Color Blend(Color a, Color b, double t)
    {
        double clamped = Math.Clamp(t, 0.0, 1.0);
        byte r = (byte)Math.Clamp((int)Math.Round(a.R + (b.R - a.R) * clamped), 0, 255);
        byte g = (byte)Math.Clamp((int)Math.Round(a.G + (b.G - a.G) * clamped), 0, 255);
        byte bVal = (byte)Math.Clamp((int)Math.Round(a.B + (b.B - a.B) * clamped), 0, 255);
        byte alpha = (byte)Math.Clamp((int)Math.Round(a.A + (b.A - a.A) * clamped), 0, 255);
        return Color.FromArgb(alpha, r, g, bVal);
    }
}
