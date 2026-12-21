namespace Beshkan.Services;

using System;
using System.Windows;
using Beshkan.Models;
using Color = System.Windows.Media.Color;
using ResourceDictionary = System.Windows.ResourceDictionary;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

public static class ThemeManager
{
    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static void ApplyTheme(ResourceDictionary target, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(target);

        var palette = ThemePalette.CreateFromSettings(settings);
        var primaryInk = ThemePalette.GetContrastInk(palette.MainBackground);
        bool isLightSurface = primaryInk.R < 128;

        target["TitleBarBrush"] = CreateFrozenBrush(palette.TitleBar);
        target["TitleBarTopBrush"] = CreateFrozenBrush(ThemePalette.ShiftBrightness(palette.TitleBar, 0.16));
        target["TitleBarBottomBrush"] = CreateFrozenBrush(ThemePalette.ShiftBrightness(palette.TitleBar, -0.18));
        target["TitleBarTextBrush"] = CreateFrozenBrush(ThemePalette.GetContrastInk(palette.TitleBar));

        target["MainBackgroundBrush"] = CreateFrozenBrush(palette.MainBackground);
        target["SidebarBrush"] = CreateFrozenBrush(palette.Sidebar);
        target["SidebarSelectedBrush"] = CreateFrozenBrush(ThemePalette.Blend(palette.Sidebar, palette.AccentText, 0.22));
        target["SidebarHoverBrush"] = CreateFrozenBrush(ThemePalette.Blend(palette.Sidebar, palette.AccentText, 0.12));

        target["ControlSurfaceBrush"] = CreateFrozenBrush(palette.ControlSurface);
        target["ControlBorderBrush"] = CreateFrozenBrush(ThemePalette.Blend(palette.ControlSurface, primaryInk, 0.24));
        target["BevelLightBrush"] = CreateFrozenBrush(ThemePalette.ShiftBrightness(palette.ControlSurface, 0.20));
        target["BevelShadowBrush"] = CreateFrozenBrush(ThemePalette.ShiftBrightness(palette.ControlSurface, -0.22));

        target["AccentBrush"] = CreateFrozenBrush(palette.AccentText);
        target["PrimaryTextBrush"] = CreateFrozenBrush(primaryInk);
        target["SecondaryTextBrush"] = CreateFrozenBrush(ThemePalette.Blend(primaryInk, palette.MainBackground, 0.35));

        target["StatusOkBrush"] = CreateFrozenBrush(isLightSurface ? Color.FromRgb(0x16, 0xA3, 0x4A) : Color.FromRgb(0x4A, 0xDE, 0x80));
        target["StatusWarnBrush"] = CreateFrozenBrush(isLightSurface ? Color.FromRgb(0xD9, 0x77, 0x06) : Color.FromRgb(0xFA, 0xCC, 0x15));
        target["StatusFailBrush"] = CreateFrozenBrush(isLightSurface ? Color.FromRgb(0xDC, 0x26, 0x26) : Color.FromRgb(0xF8, 0x71, 0x71));

        target["HandHaloBrush"] = CreateFrozenBrush(Color.FromRgb(0xFA, 0xCC, 0x15));
    }
}
