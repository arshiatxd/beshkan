namespace Beshkan;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;
using Beshkan.Controls;
using Beshkan.Models;
using Beshkan.Services;
using BeshkanThemeMode = Beshkan.Models.ThemeMode;

public partial class MainWindow : Window
{
    private enum ThemeSlot
    {
        TitleBar,
        MainBg,
        Sidebar,
        ControlSurface,
        Accent,
        HandSkin
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private const int MonitorDefaultToNearest = 0x00000002;
    private const int WmGetMinMaxInfo = 0x0024;

    public static readonly DependencyProperty IsCompactLayoutProperty = DependencyProperty.Register(
        nameof(IsCompactLayout),
        typeof(bool),
        typeof(MainWindow),
        new PropertyMetadata(false)
    );

    public bool IsCompactLayout
    {
        get => (bool)GetValue(IsCompactLayoutProperty);
        set => SetValue(IsCompactLayoutProperty, value);
    }

    private int _activeViewIndex;
    private long _lastLatencyMs;
    private ThemeSlot _activeSlot = ThemeSlot.TitleBar;
    private bool _suppressColorWheelEvent;
    private bool _suppressThemeModeEvent;
    private bool _isDrawerMode;
    private bool _isDrawerOpen;
    private int _drawerAnimVersion;
    private HwndSource? _hwndSource;
    private string? _editingGameId;
    private bool _isSocialModalMode;
    private bool _isSocialQuickSelectMode;
    private readonly Dictionary<string, Button> _presetButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _platformButtons = new(StringComparer.OrdinalIgnoreCase);
    private bool _isUpdatingModalFields;
    private string _lastAutoFilledName = string.Empty;

    public sealed class GameRowModel : INotifyPropertyChanged
    {
        private bool _isSelected;
        private bool _canToggle = true;
        private Brush _cardBorderBrush = Brushes.Gray;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string ExecutablePath { get; init; } = string.Empty;
        public Visibility PathVisibility { get; init; } = Visibility.Visible;
        public string BadgeText { get; init; } = string.Empty;
        public Brush BadgeBrush { get; init; } = Brushes.Gray;
        public string DomainsSummary { get; init; } = string.Empty;
        public FlowDirection CardFlowDirection { get; init; } = FlowDirection.RightToLeft;
        public string SelectedBadgeText { get; init; } = "انتخاب‌شده";
        public string EditButtonText { get; init; } = "ویرایش";
        public string DeleteButtonText { get; init; } = "حذف";
        public Visibility DeleteVisibility { get; init; } = Visibility.Collapsed;
        public GameEntry OriginalEntry { get; init; } = null!;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActiveBadgeVisibility)));
                }
            }
        }

        public bool CanToggle
        {
            get => _canToggle;
            set
            {
                if (_canToggle != value)
                {
                    _canToggle = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanToggle)));
                }
            }
        }

        public Visibility ActiveBadgeVisibility => _isSelected ? Visibility.Visible : Visibility.Collapsed;

        public Brush CardBorderBrush
        {
            get => _cardBorderBrush;
            set
            {
                if (!ReferenceEquals(_cardBorderBrush, value))
                {
                    _cardBorderBrush = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CardBorderBrush)));
                }
            }
        }
    }

    public sealed class SocialRowModel : INotifyPropertyChanged
    {
        private bool _isSelected;
        private bool _canToggle = true;
        private Brush _cardBorderBrush = Brushes.Gray;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string ExecutablePath { get; init; } = string.Empty;
        public Visibility PathVisibility { get; init; } = Visibility.Collapsed;
        public string BadgeText { get; init; } = string.Empty;
        public Brush BadgeBrush { get; init; } = Brushes.Gray;
        public string DomainsSummary { get; init; } = string.Empty;
        public FlowDirection CardFlowDirection { get; init; } = FlowDirection.RightToLeft;
        public string SelectedBadgeText { get; init; } = "انتخاب‌شده";
        public string EditButtonText { get; init; } = "ویرایش";
        public string DeleteButtonText { get; init; } = "حذف";
        public Visibility DeleteVisibility { get; init; } = Visibility.Collapsed;
        public GameEntry OriginalEntry { get; init; } = null!;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActiveBadgeVisibility)));
                }
            }
        }

        public bool CanToggle
        {
            get => _canToggle;
            set
            {
                if (_canToggle != value)
                {
                    _canToggle = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanToggle)));
                }
            }
        }

        public Visibility ActiveBadgeVisibility => _isSelected ? Visibility.Visible : Visibility.Collapsed;

        public Brush CardBorderBrush
        {
            get => _cardBorderBrush;
            set
            {
                if (!ReferenceEquals(_cardBorderBrush, value))
                {
                    _cardBorderBrush = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CardBorderBrush)));
                }
            }
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WindowProc);
    }

    private void DetachWindowHook()
    {
        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(WindowProc);
            _hwndSource = null;
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmGetMinMaxInfo)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            IntPtr monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (GetMonitorInfo(monitor, ref mi))
                {
                    mmi.ptMaxPosition.X = Math.Abs(mi.rcWork.Left - mi.rcMonitor.Left);
                    mmi.ptMaxPosition.Y = Math.Abs(mi.rcWork.Top - mi.rcMonitor.Top);
                    mmi.ptMaxSize.X = Math.Abs(mi.rcWork.Right - mi.rcWork.Left);
                    mmi.ptMaxSize.Y = Math.Abs(mi.rcWork.Bottom - mi.rcWork.Top);
                }
            }
            Marshal.StructureToPtr(mmi, lParam, false);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.MinimizeToTray)
        {
            Hide();
            ShowInTaskbar = false;
        }
        else
        {
            WindowState = WindowState.Minimized;
        }
    }

    private void MaximizeBtn_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.MinimizeToTray)
        {
            Hide();
            ShowInTaskbar = false;
        }
        else
        {
            Close();
        }
    }

    private void TabConnect_Click(object sender, RoutedEventArgs e) => SwitchView(0);
    private void TabScan_Click(object sender, RoutedEventArgs e) => SwitchView(1);
    private void TabSocial_Click(object sender, RoutedEventArgs e) => SwitchView(2);
    private void TabConfigs_Click(object sender, RoutedEventArgs e) => SwitchView(3);
    private void TabSettings_Click(object sender, RoutedEventArgs e) => SwitchView(4);

    private void SwitchView(int index)
    {
        _activeViewIndex = index;
        ConnectView.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        GameScanView.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        SocialScanView.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        ConfigsView.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;

        TabConnectBtn.Tag = index == 0 ? "Selected" : null;
        TabScanBtn.Tag = index == 1 ? "Selected" : null;
        TabSocialBtn.Tag = index == 2 ? "Selected" : null;
        TabConfigsBtn.Tag = index == 3 ? "Selected" : null;
        TabSettingsBtn.Tag = index == 4 ? "Selected" : null;

        DrawerConnectBtn.Tag = index == 0 ? "Selected" : null;
        DrawerScanBtn.Tag = index == 1 ? "Selected" : null;
        DrawerSocialBtn.Tag = index == 2 ? "Selected" : null;
        DrawerConfigsBtn.Tag = index == 3 ? "Selected" : null;
        DrawerSettingsBtn.Tag = index == 4 ? "Selected" : null;

        UpdateMobileViewTitle(index);

        CloseMobileDrawer();

        if (index == 1)
        {
            RefreshGamesList(GameSearchBox.Text);
        }
        else if (index == 2)
        {
            RefreshSocialList(SocialSearchBox.Text);
        }
        else if (index == 3)
        {
            SyncConfigsControls();
        }
    }

    private void InitializeVisuals()
    {
        TabConnectBtn.Tag = "Selected";
        DrawerConnectBtn.Tag = "Selected";
        ThemeWheel.ColorChanged += ThemeWheel_ColorChanged;
        SizeChanged += OnWindowSizeChanged;
        PreviewKeyDown += OnWindowPreviewKeyDown;

        _suppressThemeModeEvent = true;
        switch (_settings.ThemeMode)
        {
            case BeshkanThemeMode.Light:
                ThemeLightRadio.IsChecked = true;
                break;
            case BeshkanThemeMode.Dark:
                ThemeDarkRadio.IsChecked = true;
                break;
            case BeshkanThemeMode.Custom:
                ThemeCustomRadio.IsChecked = true;
                break;
        }
        _suppressThemeModeEvent = false;

        MinimizeToTrayCheckBox.IsChecked = _settings.MinimizeToTray;
        SoundEnabledCheckBox.IsChecked = _settings.SoundEnabled;
        DiscordToggle.IsChecked = _settings.DiscordEnabled;

        PopulateFontFamilyCombo();
        SyncLanguageAndFontControls();
        ApplyTypography();
        ApplyLanguage(refreshLists: false);

        if (ThemePalette.TryParseHex(_settings.HandSkinHex, out var skinColor))
        {
            HandControl.SkinColor = skinColor;
        }

        SyncSelectedGames(persist: false);
        PopulateThemePresets();
        UpdatePresetSelectionHighlight();
        UpdateChipHighlight();
        SyncColorWheelToActiveSlot();
        SyncSelectedSocialApps(persist: false);
        SyncConfigsControls();
        RefreshGamesList();
        RefreshSocialList();
        PopulateQuickSelect();
        PopulatePresetCombo();
        UpdateResponsiveLayout();
    }

    private void Chip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border border || border.Tag is not string tag)
        {
            return;
        }

        _activeSlot = tag switch
        {
            "TitleBar" => ThemeSlot.TitleBar,
            "MainBg" => ThemeSlot.MainBg,
            "Sidebar" => ThemeSlot.Sidebar,
            "ControlSurface" => ThemeSlot.ControlSurface,
            "Accent" => ThemeSlot.Accent,
            "HandSkin" => ThemeSlot.HandSkin,
            _ => ThemeSlot.TitleBar
        };

        UpdateChipHighlight();
        SyncColorWheelToActiveSlot();
    }

    private void UpdateChipHighlight()
    {
        var accentBrush = (Brush)FindResource("AccentBrush");
        var borderBrush = (Brush)FindResource("ControlBorderBrush");

        ChipTitleBar.BorderBrush = _activeSlot == ThemeSlot.TitleBar ? accentBrush : borderBrush;
        ChipTitleBar.BorderThickness = new Thickness(_activeSlot == ThemeSlot.TitleBar ? 2 : 1);

        ChipMainBg.BorderBrush = _activeSlot == ThemeSlot.MainBg ? accentBrush : borderBrush;
        ChipMainBg.BorderThickness = new Thickness(_activeSlot == ThemeSlot.MainBg ? 2 : 1);

        ChipSidebar.BorderBrush = _activeSlot == ThemeSlot.Sidebar ? accentBrush : borderBrush;
        ChipSidebar.BorderThickness = new Thickness(_activeSlot == ThemeSlot.Sidebar ? 2 : 1);

        ChipControlSurface.BorderBrush = _activeSlot == ThemeSlot.ControlSurface ? accentBrush : borderBrush;
        ChipControlSurface.BorderThickness = new Thickness(_activeSlot == ThemeSlot.ControlSurface ? 2 : 1);

        ChipAccent.BorderBrush = _activeSlot == ThemeSlot.Accent ? accentBrush : borderBrush;
        ChipAccent.BorderThickness = new Thickness(_activeSlot == ThemeSlot.Accent ? 2 : 1);

        ChipHandSkin.BorderBrush = _activeSlot == ThemeSlot.HandSkin ? accentBrush : borderBrush;
        ChipHandSkin.BorderThickness = new Thickness(_activeSlot == ThemeSlot.HandSkin ? 2 : 1);
    }

    private void SyncColorWheelToActiveSlot()
    {
        _suppressColorWheelEvent = true;
        try
        {
            string hex = _activeSlot switch
            {
                ThemeSlot.TitleBar => _settings.TitleBarHex,
                ThemeSlot.MainBg => _settings.MainBackgroundHex,
                ThemeSlot.Sidebar => _settings.SidebarHex,
                ThemeSlot.ControlSurface => _settings.ControlSurfaceHex,
                ThemeSlot.Accent => _settings.AccentTextHex,
                ThemeSlot.HandSkin => _settings.HandSkinHex,
                _ => _settings.TitleBarHex
            };

            if (ThemePalette.TryParseHex(hex, out var color))
            {
                ThemeWheel.SelectedColor = color;
            }
        }
        finally
        {
            _suppressColorWheelEvent = false;
        }
    }

    private void ThemeWheel_ColorChanged(object? sender, Color color)
    {
        if (_suppressColorWheelEvent)
        {
            return;
        }

        string hex = ThemePalette.ToHex(color);

        if (_activeSlot == ThemeSlot.HandSkin)
        {
            _settings.HandSkinHex = hex;
            HandControl.SkinColor = color;
        }
        else
        {
            _settings.ThemeMode = BeshkanThemeMode.Custom;
            _suppressThemeModeEvent = true;
            ThemeCustomRadio.IsChecked = true;
            _suppressThemeModeEvent = false;

            switch (_activeSlot)
            {
                case ThemeSlot.TitleBar:
                    _settings.TitleBarHex = hex;
                    break;
                case ThemeSlot.MainBg:
                    _settings.MainBackgroundHex = hex;
                    break;
                case ThemeSlot.Sidebar:
                    _settings.SidebarHex = hex;
                    break;
                case ThemeSlot.ControlSurface:
                    _settings.ControlSurfaceHex = hex;
                    break;
                case ThemeSlot.Accent:
                    _settings.AccentTextHex = hex;
                    break;
            }

            ThemeManager.ApplyTheme(Application.Current.Resources, _settings);
            UpdatePresetSelectionHighlight();
        }

        SettingsStore.SaveSettings(_settings);
    }

    private void PopulateThemePresets()
    {
        ThemePresetsPanel.Children.Clear();
        _presetButtons.Clear();

        foreach (var preset in ThemePalette.Presets)
        {
            var dots = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };

            dots.Children.Add(new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(preset.Palette.TitleBar),
                Stroke = Brushes.Gray,
                StrokeThickness = 0.6,
                Margin = new Thickness(0, 0, 2, 0)
            });
            dots.Children.Add(new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(preset.Palette.MainBackground),
                Stroke = Brushes.Gray,
                StrokeThickness = 0.6
            });

            var label = new TextBlock
            {
                Text = IsEnglish ? preset.EnglishName : preset.Name,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");

            var contentPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            contentPanel.Children.Add(dots);
            contentPanel.Children.Add(label);

            var button = new Button
            {
                Style = (Style)FindResource("XpActionButtonStyle"),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 3, 6, 3),
                Tag = preset.Id,
                Content = contentPanel
            };
            var capture = preset;
            button.Click += (_, _) => ApplyThemePreset(capture);

            _presetButtons[preset.Id] = button;
            ThemePresetsPanel.Children.Add(button);
        }
    }

    private void ApplyThemePreset(ThemePreset preset)
    {
        _settings.ThemeMode = preset.Mode;
        CopyPaletteHexesToSettings(preset.Palette);

        _suppressThemeModeEvent = true;
        ThemeLightRadio.IsChecked = preset.Mode == BeshkanThemeMode.Light;
        ThemeDarkRadio.IsChecked = preset.Mode == BeshkanThemeMode.Dark;
        ThemeCustomRadio.IsChecked = preset.Mode == BeshkanThemeMode.Custom;
        _suppressThemeModeEvent = false;

        ThemeManager.ApplyTheme(Application.Current.Resources, _settings);
        SettingsStore.SaveSettings(_settings);
        SyncColorWheelToActiveSlot();
        UpdatePresetSelectionHighlight();
    }

    private void CopyPaletteHexesToSettings(ThemePalette palette)
    {
        _settings.TitleBarHex = ThemePalette.ToHex(palette.TitleBar);
        _settings.MainBackgroundHex = ThemePalette.ToHex(palette.MainBackground);
        _settings.SidebarHex = ThemePalette.ToHex(palette.Sidebar);
        _settings.ControlSurfaceHex = ThemePalette.ToHex(palette.ControlSurface);
        _settings.AccentTextHex = ThemePalette.ToHex(palette.AccentText);
    }

    private void UpdatePresetSelectionHighlight()
    {
        if (_presetButtons.Count == 0)
        {
            return;
        }

        var active = ThemePalette.CreateFromSettings(_settings);
        var accentBrush = (Brush)FindResource("AccentBrush");
        var borderBrush = (Brush)FindResource("ControlBorderBrush");

        foreach (var preset in ThemePalette.Presets)
        {
            if (!_presetButtons.TryGetValue(preset.Id, out var btn))
            {
                continue;
            }

            bool isMatch =
                _settings.ThemeMode == preset.Mode &&
                active.TitleBar == preset.Palette.TitleBar &&
                active.MainBackground == preset.Palette.MainBackground &&
                active.Sidebar == preset.Palette.Sidebar &&
                active.ControlSurface == preset.Palette.ControlSurface &&
                active.AccentText == preset.Palette.AccentText;

            btn.BorderBrush = isMatch ? accentBrush : borderBrush;
            btn.BorderThickness = new Thickness(isMatch ? 2 : 1);
        }
    }

    private void ThemeMode_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressThemeModeEvent)
        {
            return;
        }

        if (ThemeLightRadio.IsChecked == true)
        {
            _settings.ThemeMode = BeshkanThemeMode.Light;
            CopyPaletteHexesToSettings(ThemePalette.XpLight);
        }
        else if (ThemeDarkRadio.IsChecked == true)
        {
            _settings.ThemeMode = BeshkanThemeMode.Dark;
            CopyPaletteHexesToSettings(ThemePalette.XpDark);
        }
        else if (ThemeCustomRadio.IsChecked == true)
        {
            _settings.ThemeMode = BeshkanThemeMode.Custom;
        }

        ThemeManager.ApplyTheme(Application.Current.Resources, _settings);
        SettingsStore.SaveSettings(_settings);
        SyncColorWheelToActiveSlot();
        UpdatePresetSelectionHighlight();
    }

    private void ResetThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        ApplyThemePreset(ThemePalette.Presets[0]);
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void DrawerToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isDrawerOpen)
        {
            CloseMobileDrawer();
        }
        else
        {
            OpenMobileDrawer();
        }
    }

    private void CloseDrawerBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseMobileDrawer();
    }

    private void MobileDrawerOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        CloseMobileDrawer();
    }

    private void MobileDrawerPanel_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        if (UpdateModal.Visibility == Visibility.Visible)
        {
            UpdateLaterBtn_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (GameEditModal.Visibility == Visibility.Visible)
        {
            GameEditModal.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
        else if (SyncModal.Visibility == Visibility.Visible)
        {
            SyncModal.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
        else if (PrivacyModal.Visibility == Visibility.Visible)
        {
            PrivacyModal.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
        else if (QuickSelectOverlay.Visibility == Visibility.Visible)
        {
            QuickSelectOverlay.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
        else if (_isDrawerOpen)
        {
            CloseMobileDrawer();
            e.Handled = true;
        }
    }

    private void OpenMobileDrawer()
    {
        if (!_isDrawerMode || _isDrawerOpen)
        {
            return;
        }

        _isDrawerOpen = true;
        _drawerAnimVersion++;

        double closedX = IsEnglish ? -220 : 220;
        double startX = MobileDrawerOverlay.Visibility == Visibility.Visible ? MobileDrawerTranslate.X : closedX;
        MobileDrawerOverlay.Visibility = Visibility.Visible;
        MobileDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        MobileDrawerTranslate.X = startX;

        var slideIn = new DoubleAnimation(0, TimeSpan.FromSeconds(0.20))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        MobileDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, slideIn);
    }

    private void CloseMobileDrawer(bool immediate = false)
    {
        if (!_isDrawerOpen && MobileDrawerOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        double closedX = IsEnglish ? -220 : 220;
        _isDrawerOpen = false;
        int version = ++_drawerAnimVersion;
        double currentX = MobileDrawerTranslate.X;
        MobileDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, null);

        if (immediate)
        {
            MobileDrawerTranslate.X = closedX;
            MobileDrawerOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        MobileDrawerTranslate.X = currentX;
        var slideOut = new DoubleAnimation(closedX, TimeSpan.FromSeconds(0.13))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        slideOut.Completed += (_, _) =>
        {
            if (!_isDrawerOpen && _drawerAnimVersion == version)
            {
                MobileDrawerOverlay.Visibility = Visibility.Collapsed;
            }
        };
        MobileDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, slideOut);
    }

    private void UpdateResponsiveLayout()
    {
        double winWidth = ActualWidth > 0 ? ActualWidth : Width;
        double winHeight = ActualHeight > 0 ? ActualHeight : Height;

        bool drawerMode = winWidth < 600;
        _isDrawerMode = drawerMode;

        if (drawerMode)
        {
            DesktopSidebar.Visibility = Visibility.Collapsed;
            MobileHeaderBar.Visibility = Visibility.Visible;
        }
        else
        {
            DesktopSidebar.Visibility = Visibility.Visible;
            MobileHeaderBar.Visibility = Visibility.Collapsed;
            CloseMobileDrawer(immediate: true);
        }

        ApplyShellDirection();

        double contentWidth = drawerMode ? Math.Max(280, winWidth - 2) : Math.Max(300, winWidth - 192);
        bool compact = contentWidth < 470;
        IsCompactLayout = compact;

        double maxFromWidth = drawerMode ? Math.Min(172, contentWidth * 0.48) : contentWidth - 80;
        double maxFromHeight = winHeight - (drawerMode ? 305 : 265);
        double handSize = Math.Clamp(Math.Min(maxFromWidth, maxFromHeight), 104, 205);
        HandControl.Width = handSize;
        HandControl.Height = handSize;

        QuickBarBorder.Margin = compact ? new Thickness(10, 0, 10, 10) : new Thickness(18, 0, 18, 14);
        QuickBarBorder.Padding = compact ? new Thickness(10, 8, 10, 8) : new Thickness(12, 10, 12, 10);
        GameScanHeaderGrid.Margin = compact ? new Thickness(10, 8, 10, 6) : new Thickness(14, 10, 14, 8);
        GameScanStatusBorder.Margin = compact ? new Thickness(10, 0, 10, 6) : new Thickness(14, 0, 14, 8);
        GamesScrollViewer.Margin = compact ? new Thickness(10, 0, 10, 10) : new Thickness(14, 0, 14, 12);
        SocialScanHeaderGrid.Margin = compact ? new Thickness(10, 8, 10, 6) : new Thickness(14, 10, 14, 8);
        SocialScanStatusBorder.Margin = compact ? new Thickness(10, 0, 10, 6) : new Thickness(14, 0, 14, 8);
        SocialScrollViewer.Margin = compact ? new Thickness(10, 0, 10, 10) : new Thickness(14, 0, 14, 12);
        SettingsScrollViewer.Margin = compact ? new Thickness(10, 8, 10, 8) : new Thickness(14, 10, 14, 10);
        GameEditModalCard.Margin = compact ? new Thickness(8) : new Thickness(14);

        if (compact)
        {
            Grid.SetRow(DiscordPanel, 0);
            Grid.SetColumn(DiscordPanel, 0);
            Grid.SetColumnSpan(DiscordPanel, 2);
            DiscordPanel.HorizontalAlignment = HorizontalAlignment.Center;

            Grid.SetRow(GameSelectorBtn, 1);
            Grid.SetColumn(GameSelectorBtn, 0);
            Grid.SetColumnSpan(GameSelectorBtn, 2);
            GameSelectorBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            GameSelectorBtn.Margin = new Thickness(0, 8, 0, 0);

            Grid.SetRow(SocialSelectorBtn, 2);
            Grid.SetColumn(SocialSelectorBtn, 0);
            Grid.SetColumnSpan(SocialSelectorBtn, 2);
            SocialSelectorBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            SocialSelectorBtn.Margin = new Thickness(0, 8, 0, 0);

            Grid.SetRow(GameSearchContainer, 0);
            Grid.SetColumn(GameSearchContainer, 0);
            Grid.SetColumnSpan(GameSearchContainer, 2);
            GameSearchContainer.HorizontalAlignment = HorizontalAlignment.Stretch;
            GameSearchContainer.Width = double.NaN;
            GameSearchContainer.Margin = new Thickness(0, 0, 0, 8);

            Grid.SetRow(GameScanActionsPanel, 1);
            Grid.SetColumn(GameScanActionsPanel, 0);
            Grid.SetColumnSpan(GameScanActionsPanel, 2);
            GameScanActionsPanel.HorizontalAlignment = HorizontalAlignment.Stretch;

            Grid.SetRow(SocialSearchContainer, 0);
            Grid.SetColumn(SocialSearchContainer, 0);
            Grid.SetColumnSpan(SocialSearchContainer, 2);
            SocialSearchContainer.HorizontalAlignment = HorizontalAlignment.Stretch;
            SocialSearchContainer.Width = double.NaN;
            SocialSearchContainer.Margin = new Thickness(0, 0, 0, 8);

            Grid.SetRow(SocialScanActionsPanel, 1);
            Grid.SetColumn(SocialScanActionsPanel, 0);
            Grid.SetColumnSpan(SocialScanActionsPanel, 2);
            SocialScanActionsPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        else
        {
            Grid.SetRow(DiscordPanel, 0);
            Grid.SetColumn(DiscordPanel, 0);
            Grid.SetColumnSpan(DiscordPanel, 1);
            DiscordPanel.HorizontalAlignment = HorizontalAlignment.Left;

            Grid.SetRow(GameSelectorBtn, 0);
            Grid.SetColumn(GameSelectorBtn, 1);
            Grid.SetColumnSpan(GameSelectorBtn, 1);
            GameSelectorBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            GameSelectorBtn.Margin = new Thickness(10, 0, 0, 0);

            Grid.SetRow(SocialSelectorBtn, 1);
            Grid.SetColumn(SocialSelectorBtn, 0);
            Grid.SetColumnSpan(SocialSelectorBtn, 2);
            SocialSelectorBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            SocialSelectorBtn.Margin = new Thickness(0, 8, 0, 0);

            Grid.SetRow(GameSearchContainer, 0);
            Grid.SetColumn(GameSearchContainer, 0);
            Grid.SetColumnSpan(GameSearchContainer, 2);
            GameSearchContainer.HorizontalAlignment = HorizontalAlignment.Stretch;
            GameSearchContainer.Width = double.NaN;
            GameSearchContainer.Margin = new Thickness(0, 0, 0, 6);

            Grid.SetRow(GameScanActionsPanel, 1);
            Grid.SetColumn(GameScanActionsPanel, 0);
            Grid.SetColumnSpan(GameScanActionsPanel, 2);
            GameScanActionsPanel.HorizontalAlignment = IsEnglish ? HorizontalAlignment.Left : HorizontalAlignment.Right;

            Grid.SetRow(SocialSearchContainer, 0);
            Grid.SetColumn(SocialSearchContainer, 0);
            Grid.SetColumnSpan(SocialSearchContainer, 2);
            SocialSearchContainer.HorizontalAlignment = HorizontalAlignment.Stretch;
            SocialSearchContainer.Width = double.NaN;
            SocialSearchContainer.Margin = new Thickness(0, 0, 0, 6);

            Grid.SetRow(SocialScanActionsPanel, 1);
            Grid.SetColumn(SocialScanActionsPanel, 0);
            Grid.SetColumnSpan(SocialScanActionsPanel, 2);
            SocialScanActionsPanel.HorizontalAlignment = IsEnglish ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }
    }

    private void EmojiSkin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement el || el.Tag is not string hex)
        {
            return;
        }

        if (ThemePalette.TryParseHex(hex, out var color))
        {
            _settings.HandSkinHex = hex;
            HandControl.SkinColor = color;
            SettingsStore.SaveSettings(_settings);

            if (_activeSlot == ThemeSlot.HandSkin)
            {
                _suppressColorWheelEvent = true;
                ThemeWheel.SelectedColor = color;
                _suppressColorWheelEvent = false;
            }
        }
    }

    private void SettingCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        _settings.MinimizeToTray = MinimizeToTrayCheckBox.IsChecked == true;
        _settings.SoundEnabled = SoundEnabledCheckBox.IsChecked == true;
        SettingsStore.SaveSettings(_settings);
    }

    private void ViewLogBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LogModal == null || LogViewerBox == null) return;
        LogViewerBox.Text = BuildDiagnosticLogText();
        LogViewerBox.ScrollToEnd();
        LogModal.Visibility = Visibility.Visible;
    }

    private void CopyLogBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string log = BuildDiagnosticLogText();
            Clipboard.SetText(log);
            if (CopyLogBtn != null)
            {
                CopyLogBtn.Content = T("کپی شد ✓", "Copied ✓");
            }
        }
        catch
        {
        }
    }

    private void CloseLogBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LogModal != null)
        {
            LogModal.Visibility = Visibility.Collapsed;
        }
        if (CopyLogBtn != null)
        {
            CopyLogBtn.Content = T("کپی لاگ", "Copy Log");
        }
    }

    private void PrivacyBtn_Click(object sender, RoutedEventArgs e)
    {
        PrivacyModal.Visibility = Visibility.Visible;
    }

    private void ClosePrivacyModal_Click(object sender, RoutedEventArgs e)
    {
        PrivacyModal.Visibility = Visibility.Collapsed;
    }

    private void ModalOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == GameEditModal)
        {
            GameEditModal.Visibility = Visibility.Collapsed;
        }
        else if (e.OriginalSource == UpdateModal && !_updateDownloading)
        {
            HideUpdate();
        }
        else if (e.OriginalSource == PrivacyModal)
        {
            PrivacyModal.Visibility = Visibility.Collapsed;
        }
        else if (e.OriginalSource == LogModal)
        {
            CloseLogBtn_Click(sender, e);
        }
        else if (e.OriginalSource == IspSelectModal)
        {
            IspSelectModal.Visibility = Visibility.Collapsed;
        }
        else if (e.OriginalSource == SyncModal)
        {
            SyncModal.Visibility = Visibility.Collapsed;
        }
    }

    private void QuickSelectOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == QuickSelectOverlay)
        {
            QuickSelectOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void CloseQuickSelect_Click(object sender, RoutedEventArgs e)
    {
        QuickSelectOverlay.Visibility = Visibility.Collapsed;
    }

    private void GameSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string text = GameSearchBox.Text;
        GameSearchWatermark.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshGamesList(text);
    }

    private void RefreshGamesList(string filter = "")
    {
        var list = new List<GameRowModel>();
        var okBrush = (Brush)FindResource("StatusOkBrush");
        var warnBrush = (Brush)FindResource("StatusWarnBrush");
        var accentBrush = (Brush)FindResource("AccentBrush");
        var borderDefaultBrush = (Brush)FindResource("ControlBorderBrush");
        var selectedIds = new HashSet<string>(_settings.SelectedGameIds, StringComparer.OrdinalIgnoreCase);
        bool canToggle = !_isConnected && Volatile.Read(ref _isProcessing) == 0;

        var source = _games.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(filter))
        {
            string trimmed = filter.Trim();
            source = source.Where(g => g.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var entry in source
            .OrderByDescending(g => selectedIds.Contains(g.Id))
            .ThenByDescending(g => g.IsInstalled))
        {
            string badgeText;
            Brush badgeBrush;

            if (entry.IsInstalled)
            {
                badgeText = T("نصب‌شده", "Installed");
                badgeBrush = okBrush;
            }
            else if (entry.IsCustom)
            {
                badgeText = T("دستی", "Custom");
                badgeBrush = warnBrush;
            }
            else
            {
                badgeText = T("پریست", "Preset");
                badgeBrush = accentBrush;
            }

            int count = entry.Domains?.Count ?? 0;
            string summary = count == 0
                ? T("بدون شبکه اختصاصی — برای انتخاب پلتفرم، ویرایش را بزنید", "No domains configured — click Edit to select a platform")
                : (entry.IsInstalled
                    ? T($"آماده اتصال همزمان ({count} سرور فعال)", $"Ready for multi-bypass ({count} endpoints)")
                    : (entry.IsCustom
                        ? T($"تنظیم‌شده ({count} سرور فعال)", $"Configured ({count} endpoints)")
                        : T($"پریست آماده ({count} سرور فعال)", $"Ready preset ({count} endpoints)")));

            bool isSelected = selectedIds.Contains(entry.Id);
            list.Add(new GameRowModel
            {
                Id = entry.Id,
                Name = entry.Name,
                ExecutablePath = entry.ExecutablePath,
                PathVisibility = string.IsNullOrWhiteSpace(entry.ExecutablePath) ? Visibility.Collapsed : Visibility.Visible,
                BadgeText = badgeText,
                BadgeBrush = badgeBrush,
                DomainsSummary = summary,
                CardFlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
                SelectedBadgeText = T("انتخاب‌شده", "Selected"),
                EditButtonText = T("ویرایش", "Edit"),
                DeleteButtonText = T("حذف", "Delete"),
                DeleteVisibility = (entry.IsCustom || entry.IsPresetImported) ? Visibility.Visible : Visibility.Collapsed,
                OriginalEntry = entry,
                IsSelected = isSelected,
                CanToggle = canToggle,
                CardBorderBrush = isSelected ? okBrush : borderDefaultBrush
            });
        }

        GamesItemsList.ItemsSource = list;
        UpdateGameStatusBanner();
    }

    private void UpdateGameStatusBanner()
    {
        if (GameScanStatusText == null)
        {
            return;
        }

        var selected = GetSelectedGames();
        if (selected.Count == 0)
        {
            GameScanStatusText.Text = T(
                "فایل یا میانبر بازی (.exe / .lnk / .url) را اینجا بکشید یا چند بازی را همزمان روشن کنید.",
                "Drag & drop a game (.exe / .lnk / .url) here or toggle multiple games on.");
        }
        else
        {
            string names = string.Join(", ", selected.Take(5).Select(g => g.Name));
            string extra = selected.Count > 5 ? (IsEnglish ? $" and {selected.Count - 5} more" : $" و {selected.Count - 5} مورد دیگر") : string.Empty;
            GameScanStatusText.Text = IsEnglish
                ? $"{selected.Count} game(s) selected for simultaneous bypass: {names}{extra}"
                : $"{selected.Count} بازی برای اتصال همزمان انتخاب شده است: \u2066{names}\u2069{extra}";
        }
    }

    private void UpdateGameRowsCanToggle(bool canToggle)
    {
        if (GamesItemsList?.ItemsSource is not IEnumerable<GameRowModel> rows)
        {
            return;
        }

        foreach (var row in rows)
        {
            row.CanToggle = canToggle;
        }
    }

    private void SetGameSelected(string id, bool selected, bool persist = true)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _settings.SelectedGameIds.RemoveAll(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        if (selected)
        {
            _settings.SelectedGameIds.Add(id);
        }

        SyncSelectedGames(persist);

        if (GamesItemsList?.ItemsSource is IEnumerable<GameRowModel> rows)
        {
            var okBrush = (Brush)FindResource("StatusOkBrush");
            var borderDefaultBrush = (Brush)FindResource("ControlBorderBrush");
            foreach (var row in rows)
            {
                if (string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    row.IsSelected = selected;
                    row.CardBorderBrush = selected ? okBrush : borderDefaultBrush;
                    break;
                }
            }
        }
    }

    private void ToggleGameRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb && cb.DataContext is GameRowModel model)
        {
            SetGameSelected(model.Id, cb.IsChecked == true, persist: true);
        }
    }

    private void SetAllGamesSelected(bool selectAll)
    {
        _settings.SelectedGameIds.Clear();
        if (selectAll)
        {
            foreach (var game in _games)
            {
                if (!string.IsNullOrWhiteSpace(game.Id))
                {
                    _settings.SelectedGameIds.Add(game.Id);
                }
            }
        }

        SyncSelectedGames(persist: true);
        RefreshGamesList(GameSearchBox.Text);
        if (QuickSelectOverlay.Visibility == Visibility.Visible && !_isSocialQuickSelectMode)
        {
            PopulateQuickSelect();
        }
    }

    private void SelectAllGamesBtn_Click(object sender, RoutedEventArgs e) => SetAllGamesSelected(true);
    private void ClearAllGamesBtn_Click(object sender, RoutedEventArgs e) => SetAllGamesSelected(false);

    private void SelectGameRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GameRowModel model)
        {
            SelectGame(model.OriginalEntry);
            SwitchView(0);
        }
    }

    private void EditGameRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GameRowModel model)
        {
            ShowGameModal(model.OriginalEntry);
        }
    }

    private void DeleteGameRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GameRowModel model)
        {
            _games.RemoveAll(g => g.Id == model.OriginalEntry.Id);
            _settings.SelectedGameIds.RemoveAll(id => string.Equals(id, model.OriginalEntry.Id, StringComparison.OrdinalIgnoreCase));

            SettingsStore.SaveGames(_games);
            SyncSelectedGames(persist: true);
            RefreshGamesList(GameSearchBox.Text);
            if (QuickSelectOverlay.Visibility == Visibility.Visible && !_isSocialQuickSelectMode)
            {
                PopulateQuickSelect();
            }
        }
    }

    private void AddGameBtn_Click(object sender, RoutedEventArgs e)
    {
        ShowGameModal(null, isSocial: false);
    }

    private void SocialSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string text = SocialSearchBox.Text;
        SocialSearchWatermark.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshSocialList(text);
    }

    private void RefreshSocialList(string filter = "")
    {
        var list = new List<SocialRowModel>();
        var okBrush = (Brush)FindResource("StatusOkBrush");
        var warnBrush = (Brush)FindResource("StatusWarnBrush");
        var accentBrush = (Brush)FindResource("AccentBrush");
        var borderDefaultBrush = (Brush)FindResource("ControlBorderBrush");
        var selectedIds = new HashSet<string>(_settings.SelectedSocialIds, StringComparer.OrdinalIgnoreCase);
        bool canToggle = !_isConnected && Volatile.Read(ref _isProcessing) == 0;

        var source = _socialApps.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(filter))
        {
            string trimmed = filter.Trim();
            source = source.Where(s => s.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var entry in source
            .OrderByDescending(s => selectedIds.Contains(s.Id))
            .ThenByDescending(s => s.IsInstalled))
        {
            string badgeText;
            Brush badgeBrush;

            if (entry.IsInstalled)
            {
                badgeText = T("نصب‌شده", "Installed");
                badgeBrush = okBrush;
            }
            else if (entry.IsCustom)
            {
                badgeText = T("دستی", "Custom");
                badgeBrush = warnBrush;
            }
            else
            {
                badgeText = T("پریست", "Preset");
                badgeBrush = accentBrush;
            }

            int count = entry.Domains?.Count ?? 0;
            string summary = count == 0
                ? T("بدون دامنه اختصاصی — برای تنظیم دامنه‌ها، ویرایش را بزنید", "No domains configured — click Edit to configure")
                : (entry.IsInstalled
                    ? T($"نصب‌شده روی سیستم ({count} دامنه فعال)", $"Installed ({count} domains)")
                    : (entry.IsCustom
                        ? T($"تنظیم‌شده ({count} دامنه فعال)", $"Configured ({count} domains)")
                        : T($"آماده اتصال همزمان ({count} دامنه فعال)", $"Ready for multi-bypass ({count} domains)")));

            bool isSelected = selectedIds.Contains(entry.Id);
            list.Add(new SocialRowModel
            {
                Id = entry.Id,
                Name = entry.Name,
                ExecutablePath = entry.ExecutablePath,
                PathVisibility = string.IsNullOrWhiteSpace(entry.ExecutablePath) ? Visibility.Collapsed : Visibility.Visible,
                BadgeText = badgeText,
                BadgeBrush = badgeBrush,
                DomainsSummary = summary,
                CardFlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
                SelectedBadgeText = T("انتخاب‌شده", "Selected"),
                EditButtonText = T("ویرایش", "Edit"),
                DeleteButtonText = T("حذف", "Delete"),
                DeleteVisibility = (entry.IsCustom || entry.IsPresetImported) ? Visibility.Visible : Visibility.Collapsed,
                OriginalEntry = entry,
                IsSelected = isSelected,
                CanToggle = canToggle,
                CardBorderBrush = isSelected ? okBrush : borderDefaultBrush
            });
        }

        SocialItemsList.ItemsSource = list;
        UpdateSocialStatusBanner();
    }

    private void UpdateSocialStatusBanner()
    {
        if (SocialScanStatusText == null)
        {
            return;
        }

        var selected = GetSelectedSocialApps();
        bool telegramSelected = selected.Any(s => string.Equals(s.Id, "telegram", StringComparison.OrdinalIgnoreCase));
        if (TelegramProxyBtn != null)
        {
            TelegramProxyBtn.Visibility = telegramSelected ? Visibility.Visible : Visibility.Collapsed;
        }

        if (selected.Count == 0)
        {
            SocialScanStatusText.Text = T(
                "هیچ شبکه اجتماعی انتخاب نشده است. کلید هر برنامه را روشن کنید تا همزمان به همه متصل شوید.",
                "No social apps or APIs selected. Toggle items on to bypass them simultaneously.");
        }
        else
        {
            string names = string.Join(", ", selected.Take(5).Select(s => s.Name));
            string extra = selected.Count > 5 ? (IsEnglish ? $" and {selected.Count - 5} more" : $" و {selected.Count - 5} مورد دیگر") : string.Empty;
            SocialScanStatusText.Text = IsEnglish
                ? $"{selected.Count} app(s)/API(s) selected for simultaneous bypass: {names}{extra}"
                : $"{selected.Count} برنامه برای اتصال همزمان انتخاب شده است: \u2066{names}\u2069{extra}";
        }
    }

    private void TelegramProxyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("tg://socks?server=127.0.0.1&port=1080")
            {
                UseShellExecute = true
            });
        }
        catch
        {
            if (SocialScanStatusText != null)
            {
                SocialScanStatusText.Text = T(
                    "تلگرام دسکتاپ یافت نشد. در تنظیمات تلگرام پروکسی SOCKS5 با آدرس 127.0.0.1 و پورت 1080 را وارد کنید.",
                    "Telegram Desktop was not found. Set SOCKS5 proxy to 127.0.0.1:1080 in Telegram settings.");
            }
        }
    }

    private void UpdateSocialRowsCanToggle(bool canToggle)
    {
        if (SocialItemsList?.ItemsSource is not IEnumerable<SocialRowModel> rows)
        {
            return;
        }

        foreach (var row in rows)
        {
            row.CanToggle = canToggle;
        }
    }

    private void SetSocialSelected(string id, bool selected, bool persist = true)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _settings.SelectedSocialIds.RemoveAll(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        if (selected)
        {
            _settings.SelectedSocialIds.Add(id);
        }

        SyncSelectedSocialApps(persist);

        if (SocialItemsList?.ItemsSource is IEnumerable<SocialRowModel> rows)
        {
            var okBrush = (Brush)FindResource("StatusOkBrush");
            var borderDefaultBrush = (Brush)FindResource("ControlBorderBrush");
            foreach (var row in rows)
            {
                if (string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    row.IsSelected = selected;
                    row.CardBorderBrush = selected ? okBrush : borderDefaultBrush;
                    break;
                }
            }
        }
    }

    private void ToggleSocialRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb && cb.DataContext is SocialRowModel model)
        {
            bool selected = cb.IsChecked == true;
            SetSocialSelected(model.Id, selected, persist: true);
        }
    }

    private void EditSocialRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SocialRowModel model)
        {
            ShowGameModal(model.OriginalEntry, isSocial: true);
        }
    }

    private void DeleteSocialRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SocialRowModel model)
        {
            _socialApps.RemoveAll(s => string.Equals(s.Id, model.OriginalEntry.Id, StringComparison.OrdinalIgnoreCase));
            _settings.SelectedSocialIds.RemoveAll(id => string.Equals(id, model.OriginalEntry.Id, StringComparison.OrdinalIgnoreCase));

            SettingsStore.SaveSocialApps(_socialApps);
            SyncSelectedSocialApps(persist: true);
            RefreshSocialList(SocialSearchBox.Text);
            if (QuickSelectOverlay.Visibility == Visibility.Visible && _isSocialQuickSelectMode)
            {
                PopulateQuickSelect();
            }
        }
    }

    private void SetAllSocialSelected(bool selectAll)
    {
        _settings.SelectedSocialIds.Clear();
        if (selectAll)
        {
            foreach (var app in _socialApps)
            {
                if (!string.IsNullOrWhiteSpace(app.Id))
                {
                    _settings.SelectedSocialIds.Add(app.Id);
                }
            }
        }

        SyncSelectedSocialApps(persist: true);
        RefreshSocialList(SocialSearchBox.Text);
        if (QuickSelectOverlay.Visibility == Visibility.Visible && _isSocialQuickSelectMode)
        {
            PopulateQuickSelect();
        }
    }

    private void SelectAllSocialBtn_Click(object sender, RoutedEventArgs e) => SetAllSocialSelected(true);
    private void ClearAllSocialBtn_Click(object sender, RoutedEventArgs e) => SetAllSocialSelected(false);
    private void QuickSelectAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isSocialQuickSelectMode) SetAllSocialSelected(true);
        else SetAllGamesSelected(true);
    }

    private void QuickSelectNoneBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isSocialQuickSelectMode) SetAllSocialSelected(false);
        else SetAllGamesSelected(false);
    }

    private void QuickSelectSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string text = QuickSelectSearchBox.Text;
        QuickSelectSearchWatermark.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
        PopulateQuickSelect();
    }

    private void AddSocialBtn_Click(object sender, RoutedEventArgs e)
    {
        ShowGameModal(null, isSocial: true);
    }

    private void PopulatePresetCombo()
    {
        ModalPresetCombo.Items.Clear();
        ModalPresetCombo.Items.Add(_isSocialModalMode
            ? T("-- انتخاب از فهرست شبکه‌های آماده --", "-- Select a social/API preset --")
            : T("-- انتخاب از فهرست بازی‌های آماده --", "-- Select a game preset --"));

        var presets = _isSocialModalMode ? BypassCatalog.SocialPresets : BypassCatalog.GamePresets;
        foreach (var preset in presets)
        {
            ModalPresetCombo.Items.Add(preset.Name);
        }
        ModalPresetCombo.SelectedIndex = 0;
    }

    private void PopulatePlatformChips()
    {
        _platformButtons.Clear();
        ModalPlatformChipsPanel.Children.Clear();

        var profiles = _isSocialModalMode ? BypassCatalog.SocialPlatformProfiles : BypassCatalog.PlatformProfiles;
        foreach (var profile in profiles)
        {
            var btn = new Button
            {
                Style = (Style)FindResource("XpChipButtonStyle"),
                Content = profile.Label,
                CommandParameter = profile
            };
            btn.Click += PlatformChip_Click;
            _platformButtons[profile.Id] = btn;
            ModalPlatformChipsPanel.Children.Add(btn);
        }
    }

    private void SetModalAdvancedExpanded(bool expanded)
    {
        ModalAdvancedPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        ModalAdvancedToggleBtn.Content = expanded
            ? T("▾ پنهان کردن تنظیمات پیشرفته", "▾ Hide advanced settings")
            : T("▸ تنظیمات پیشرفته (مسیر فایل و دامنه‌ها)", "▸ Advanced settings (path & domains)");
    }

    private void SetModalSmartStatus(string? message, string brushKey = "PrimaryTextBrush")
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            ModalSmartStatusBorder.Visibility = Visibility.Collapsed;
            ModalSmartStatusText.Text = string.Empty;
            return;
        }

        ModalSmartStatusText.Text = message;
        ModalSmartStatusText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        ModalSmartStatusBorder.Visibility = Visibility.Visible;
    }

    private void SyncPlatformChipSelectionState()
    {
        var (valid, _) = DomainListBuilder.ParseDomainList(ModalDomainsBox.Text);
        var currentDomains = new HashSet<string>(valid, StringComparer.OrdinalIgnoreCase);

        foreach (var btn in _platformButtons.Values)
        {
            if (btn.CommandParameter is not QuickPlatformProfile profile)
            {
                continue;
            }

            bool allPresent = profile.Domains.Count > 0 && profile.Domains
                .Select(DomainListBuilder.NormalizeDomain)
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .All(d => currentDomains.Contains(d!));

            btn.Tag = allPresent ? "Selected" : null;
            btn.Content = allPresent ? $"✓ {profile.Label}" : profile.Label;
        }
    }

    private void PlatformChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.CommandParameter is not QuickPlatformProfile profile)
        {
            return;
        }

        var (valid, _) = DomainListBuilder.ParseDomainList(ModalDomainsBox.Text);
        var set = new HashSet<string>(valid, StringComparer.OrdinalIgnoreCase);
        bool currentlySelected = string.Equals(btn.Tag as string, "Selected", StringComparison.Ordinal);

        if (currentlySelected)
        {
            var protectedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var otherBtn in _platformButtons.Values)
            {
                if (ReferenceEquals(otherBtn, btn) || !string.Equals(otherBtn.Tag as string, "Selected", StringComparison.Ordinal))
                {
                    continue;
                }

                if (otherBtn.CommandParameter is QuickPlatformProfile otherProfile)
                {
                    foreach (var d in otherProfile.Domains)
                    {
                        var norm = DomainListBuilder.NormalizeDomain(d);
                        if (!string.IsNullOrWhiteSpace(norm))
                        {
                            protectedDomains.Add(norm);
                        }
                    }
                }
            }

            var toRemove = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in profile.Domains)
            {
                var norm = DomainListBuilder.NormalizeDomain(d);
                if (!string.IsNullOrWhiteSpace(norm) && !protectedDomains.Contains(norm))
                {
                    toRemove.Add(norm);
                }
            }

            valid.RemoveAll(d => toRemove.Contains(d));
        }
        else
        {
            foreach (var d in profile.Domains)
            {
                var norm = DomainListBuilder.NormalizeDomain(d);
                if (!string.IsNullOrWhiteSpace(norm) && set.Add(norm))
                {
                    valid.Add(norm);
                }
            }
        }

        _isUpdatingModalFields = true;
        try
        {
            ModalDomainsBox.Text = string.Join("\n", valid);
        }
        finally
        {
            _isUpdatingModalFields = false;
        }

        SyncPlatformChipSelectionState();
        ModalValidationError.Visibility = Visibility.Collapsed;

        if (valid.Count > 0)
        {
            SetModalSmartStatus(T($"تنظیم خودکار: {valid.Count} سرور شبکه فعال آماده است.", $"Auto-configured: {valid.Count} active endpoints ready."), "StatusOkBrush");
        }
        else
        {
            SetModalSmartStatus(T("پلتفرم انتخابی برداشته شد. در صورت نیاز پلتفرم مناسب را انتخاب کنید.", "Platform removed. Pick another platform if needed."), "SecondaryTextBrush");
        }
    }

    private void ModalAdvancedToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        SetModalAdvancedExpanded(ModalAdvancedPanel.Visibility != Visibility.Visible);
    }

    private void ModalDomainsBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingModalFields)
        {
            return;
        }

        SyncPlatformChipSelectionState();
    }

    private void ShowGameModal(GameEntry? entry, bool isSocial = false)
    {
        _isUpdatingModalFields = true;
        try
        {
            _isSocialModalMode = isSocial;
            ModalRunningAppsPanel.Visibility = Visibility.Collapsed;
            PopulatePresetCombo();
            PopulatePlatformChips();
            SetModalAdvancedExpanded(false);

            ModalSourcePromptText.Text = isSocial
                ? T("فایل یا میانبر برنامه را انتخاب کنید (یا اینجا بکشید):", "Pick or drop an app executable or shortcut:")
                : T("فایل یا میانبر بازی را انتخاب کنید (یا اینجا بکشید):", "Pick or drop a game executable or shortcut:");
            ModalBrowseExeBtn.Content = isSocial
                ? T("انتخاب فایل / میانبر برنامه...", "Browse app / shortcut...")
                : T("انتخاب فایل / میانبر بازی...", "Browse game / shortcut...");
            ModalPresetPromptText.Text = isSocial
                ? T("یا انتخاب از فهرست شبکه‌های آماده:", "Or select from social/API presets:")
                : T("یا انتخاب از فهرست بازی‌های آماده:", "Or select from game presets:");
            ModalNamePromptText.Text = isSocial ? T("نام برنامه یا شبکه:", "App / service name:") : T("نام بازی:", "Game name:");
            ModalPlatformPromptText.Text = isSocial
                ? T("اگر به دامنه‌های یکی از این سرویس‌ها نیاز است انتخاب کنید (اختیاری):", "Optionally include domains from these services:")
                : T("اگر بازی روی یکی از این پلتفرم‌هاست انتخاب کنید (اختیاری):", "Optionally pick a launcher platform:");

            if (entry == null)
            {
                _editingGameId = null;
                _lastAutoFilledName = string.Empty;
                ModalTitleText.Text = isSocial ? T("افزودن شبکه اجتماعی جدید", "Add Social App / API") : T("افزودن بازی جدید", "Add Game");
                ModalGameNameBox.Text = string.Empty;
                ModalGameExeBox.Text = string.Empty;
                ModalDomainsBox.Text = string.Empty;
                ModalQuickLinkBox.Text = string.Empty;
                ModalPresetCombo.SelectedIndex = 0;
                SetModalSmartStatus(null);
            }
            else
            {
                _editingGameId = entry.Id;
                _lastAutoFilledName = entry.Name;
                ModalTitleText.Text = isSocial ? T("ویرایش شبکه اجتماعی", "Edit Social App / API") : T("ویرایش بازی", "Edit Game");
                ModalGameNameBox.Text = entry.Name;
                ModalGameExeBox.Text = entry.ExecutablePath;
                ModalDomainsBox.Text = string.Join("\n", entry.Domains ?? new List<string>());
                ModalQuickLinkBox.Text = string.Empty;
                ModalPresetCombo.SelectedIndex = 0;

                int domainCount = entry.Domains?.Count ?? 0;
                string kindLabel = isSocial ? T("برنامه", "app") : T("بازی", "game");
                if (domainCount > 0)
                {
                    SetModalSmartStatus(T($"این {kindLabel} با {domainCount} سرور شبکه تنظیم شده است.", $"This {kindLabel} is configured with {domainCount} endpoints."), "StatusOkBrush");
                }
                else
                {
                    SetModalSmartStatus(T($"این {kindLabel} هنوز پلتفرم یا سرور اختصاصی ندارد؛ می‌توانید پلتفرم زیر را انتخاب کنید.", $"This {kindLabel} has no endpoints yet; pick a platform below."), "StatusWarnBrush");
                }
            }
        }
        finally
        {
            _isUpdatingModalFields = false;
        }

        SyncPlatformChipSelectionState();
        ModalValidationError.Visibility = Visibility.Collapsed;
        GameEditModal.Visibility = Visibility.Visible;
    }

    private void ModalPresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingModalFields)
        {
            return;
        }

        int index = ModalPresetCombo.SelectedIndex;
        var presets = _isSocialModalMode ? BypassCatalog.SocialPresets : BypassCatalog.GamePresets;
        if (index > 0 && index - 1 < presets.Count)
        {
            var preset = presets[index - 1];
            _isUpdatingModalFields = true;
            try
            {
                ModalGameNameBox.Text = preset.Name;
                _lastAutoFilledName = preset.Name;
                ModalGameExeBox.Text = preset.ExecutableNames.Count > 0 ? preset.ExecutableNames[0] : string.Empty;
                ModalDomainsBox.Text = string.Join("\n", preset.Domains);
            }
            finally
            {
                _isUpdatingModalFields = false;
            }

            SyncPlatformChipSelectionState();
            string kind = _isSocialModalMode ? T("برنامه", "App") : T("بازی", "Game");
            SetModalSmartStatus(T($"{kind} «{preset.Name}» انتخاب و {preset.Domains.Count} سرور به‌صورت خودکار تنظیم شد.", $"{kind} \"{preset.Name}\" selected ({preset.Domains.Count} endpoints configured)."), "StatusOkBrush");
            ModalValidationError.Visibility = Visibility.Collapsed;
        }
    }

    private static string ResolveDropCandidatePath(string inputPath)
    {
        if (string.IsNullOrWhiteSpace(inputPath) || File.Exists(inputPath) || !Directory.Exists(inputPath))
        {
            return inputPath;
        }

        try
        {
            var topCandidates = Directory.EnumerateFiles(inputPath, "*.exe", SearchOption.TopDirectoryOnly)
                .Concat(Directory.EnumerateFiles(inputPath, "*.lnk", SearchOption.TopDirectoryOnly))
                .Concat(Directory.EnumerateFiles(inputPath, "*.url", SearchOption.TopDirectoryOnly));

            foreach (var file in topCandidates)
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(file);
                if (!name.Contains("unins", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("crash", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("setup", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("redist", StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }
            }

            foreach (var subDir in Directory.EnumerateDirectories(inputPath).Take(12))
            {
                foreach (var file in Directory.EnumerateFiles(subDir, "*.exe", SearchOption.TopDirectoryOnly))
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(file);
                    if (!name.Contains("unins", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("crash", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("setup", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("redist", StringComparison.OrdinalIgnoreCase))
                    {
                        return file;
                    }
                }
            }
        }
        catch
        {
        }

        return inputPath;
    }

    private void ApplySmartAnalysis(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return;
        }

        string targetPath = ResolveDropCandidatePath(rawPath.Trim());
        var analysis = GameAnalyzerService.AnalyzeGameSource(targetPath, _isSocialModalMode, IsEnglish);

        var mergedDomains = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (_editingGameId != null)
        {
            var (existingValid, _) = DomainListBuilder.ParseDomainList(ModalDomainsBox.Text);
            foreach (var d in existingValid)
            {
                if (seen.Add(d))
                {
                    mergedDomains.Add(d);
                }
            }
        }

        if (analysis.MatchedPreset != null)
        {
            foreach (var d in analysis.MatchedPreset.Domains)
            {
                var norm = DomainListBuilder.NormalizeDomain(d);
                if (!string.IsNullOrWhiteSpace(norm) && seen.Add(norm))
                {
                    mergedDomains.Add(norm);
                }
            }
        }

        foreach (var d in analysis.DetectedDomains)
        {
            var norm = DomainListBuilder.NormalizeDomain(d);
            if (!string.IsNullOrWhiteSpace(norm) && seen.Add(norm))
            {
                mergedDomains.Add(norm);
            }
        }

        _isUpdatingModalFields = true;
        try
        {
            string currentName = ModalGameNameBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(analysis.SuggestedName) &&
                (string.IsNullOrWhiteSpace(currentName) ||
                 string.Equals(currentName, _lastAutoFilledName, StringComparison.OrdinalIgnoreCase)))
            {
                ModalGameNameBox.Text = analysis.SuggestedName;
                _lastAutoFilledName = analysis.SuggestedName;
            }

            ModalGameExeBox.Text = !string.IsNullOrWhiteSpace(analysis.ResolvedExecutablePath)
                ? analysis.ResolvedExecutablePath
                : targetPath;

            if (mergedDomains.Count > 0 || _editingGameId == null)
            {
                ModalDomainsBox.Text = string.Join("\n", mergedDomains);
            }

            int targetPresetIdx = 0;
            if (analysis.MatchedPreset != null)
            {
                var presets = _isSocialModalMode ? BypassCatalog.SocialPresets : BypassCatalog.GamePresets;
                for (int i = 0; i < presets.Count; i++)
                {
                    if (string.Equals(presets[i].Id, analysis.MatchedPreset.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        targetPresetIdx = i + 1;
                        break;
                    }
                }
            }

            if (targetPresetIdx >= 0 && targetPresetIdx < ModalPresetCombo.Items.Count)
            {
                ModalPresetCombo.SelectedIndex = targetPresetIdx;
            }
        }
        finally
        {
            _isUpdatingModalFields = false;
        }
        SyncPlatformChipSelectionState();
        ModalValidationError.Visibility = Visibility.Collapsed;

        bool hasDomains = mergedDomains.Count > 0;
        SetModalSmartStatus(analysis.SummaryMessage, hasDomains ? "StatusOkBrush" : "StatusWarnBrush");
    }

    private void ModalQuickLinkBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyQuickResolveInput();
            e.Handled = true;
        }
    }

    private void ModalQuickResolveBtn_Click(object sender, RoutedEventArgs e) => ApplyQuickResolveInput();

    private void ApplyQuickResolveInput()
    {
        string raw = ModalQuickLinkBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            SetModalSmartStatus(T("نام یک برنامه، مسیر فایل یا لینک سایت را وارد کنید.", "Enter an app name, file path, or website URL."), "StatusWarnBrush");
            return;
        }

        var analysis = GameAnalyzerService.SmartResolveUserInput(raw, _isSocialModalMode, IsEnglish);
        if (analysis == null)
        {
            SetModalSmartStatus(T("موردی شناسایی نشد. نام دقیق‌تر، لینک سایت (مثل example.com) یا فایل .exe را انتخاب کنید.", "Could not detect anything. Try a clearer name, domain (e.g. example.com), or .exe file."), "StatusWarnBrush");
            return;
        }

        var (existingValid, _) = DomainListBuilder.ParseDomainList(ModalDomainsBox.Text);
        var seen = new HashSet<string>(existingValid, StringComparer.OrdinalIgnoreCase);
        foreach (var d in analysis.DetectedDomains)
        {
            var norm = DomainListBuilder.NormalizeDomain(d);
            if (!string.IsNullOrWhiteSpace(norm) && seen.Add(norm))
            {
                existingValid.Add(norm);
            }
        }

        _isUpdatingModalFields = true;
        try
        {
            string currentName = ModalGameNameBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(analysis.SuggestedName)
                && (string.IsNullOrWhiteSpace(currentName) || string.Equals(currentName, _lastAutoFilledName, StringComparison.OrdinalIgnoreCase)))
            {
                ModalGameNameBox.Text = analysis.SuggestedName;
                _lastAutoFilledName = analysis.SuggestedName;
            }

            if (!string.IsNullOrWhiteSpace(analysis.ResolvedExecutablePath))
            {
                ModalGameExeBox.Text = analysis.ResolvedExecutablePath;
            }

            ModalDomainsBox.Text = string.Join("\n", existingValid);
        }
        finally
        {
            _isUpdatingModalFields = false;
        }

        SyncPlatformChipSelectionState();
        ModalValidationError.Visibility = Visibility.Collapsed;
        SetModalSmartStatus(analysis.SummaryMessage, existingValid.Count > 0 ? "StatusOkBrush" : "StatusWarnBrush");
    }

    private void ModalBrowseExeBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = T(
                "بازی و میانبر (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|فایل اجرایی (*.exe)|*.exe|میانبر (*.lnk;*.url)|*.lnk;*.url|همه فایل‌ها (*.*)|*.*",
                "Apps & Shortcuts (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|Executable (*.exe)|*.exe|Shortcut (*.lnk;*.url)|*.lnk;*.url|All files (*.*)|*.*"),
            Title = T("انتخاب فایل یا میانبر بازی", "Select Executable or Shortcut"),
            DereferenceLinks = false
        };

        if (dlg.ShowDialog() == true)
        {
            ModalRunningAppsPanel.Visibility = Visibility.Collapsed;
            ApplySmartAnalysis(dlg.FileName);
        }
    }

    private async void ModalPickRunningBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ModalRunningAppsPanel.Visibility == Visibility.Visible)
        {
            ModalRunningAppsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        ModalRunningAppsList.Children.Clear();
        ModalRunningEmptyText.Text = T("در حال بررسی برنامه‌ها و بازی‌های در حال اجرا...", "Scanning running apps and games...");
        ModalRunningEmptyText.Visibility = Visibility.Visible;
        ModalRunningAppsPanel.Visibility = Visibility.Visible;

        bool socialMode = _isSocialModalMode;
        try
        {
            var running = await Task.Run(() => GameAnalyzerService.GetRunningCandidateApps(socialMode)).ConfigureAwait(false);

            await Dispatcher.InvokeAsync(() =>
            {
                if (GameEditModal.Visibility != Visibility.Visible || ModalRunningAppsPanel.Visibility != Visibility.Visible)
                {
                    return;
                }

                ModalRunningAppsList.Children.Clear();
                if (running.Count == 0)
                {
                    ModalRunningEmptyText.Text = T("در حال حاضر برنامه یا بازی فعالی پیدا نشد. فایل یا میانبر بازی را انتخاب کنید یا بکشید.", "No active apps or games detected. Browse or drop an executable/shortcut.");
                    ModalRunningEmptyText.Visibility = Visibility.Visible;
                    return;
                }

                ModalRunningEmptyText.Visibility = Visibility.Collapsed;
                foreach (var app in running)
                {
                    string netTag = app.HasActiveNetwork ? T("  • آنلاین", "  • Online") : string.Empty;
                    string labelText = app.MatchesKnownGame
                        ? $"★ {app.DisplayName}  —  {app.ProcessName}{netTag}"
                        : $"{app.DisplayName}  —  {app.ProcessName}{netTag}";
                    bool hasPersian = labelText.Any(ch => ch >= 0x0600 && ch <= 0x06FF);

                    var labelBlock = new TextBlock
                    {
                        Text = labelText,
                        FlowDirection = hasPersian ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                        TextAlignment = hasPersian ? TextAlignment.Right : TextAlignment.Left,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap
                    };
                    labelBlock.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");
                    labelBlock.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");

                    var btn = new Button
                    {
                        Style = (Style)FindResource("XpActionButtonStyle"),
                        FlowDirection = hasPersian ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        Margin = new Thickness(0, 2, 0, 2),
                        Padding = new Thickness(8, 5, 8, 5),
                        Content = labelBlock
                    };

                    var capturedPath = app.ExecutablePath;
                    btn.Click += (_, _) =>
                    {
                        ModalRunningAppsPanel.Visibility = Visibility.Collapsed;
                        ApplySmartAnalysis(capturedPath);
                    };
                    ModalRunningAppsList.Children.Add(btn);
                }
            });
        }
        catch
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                ModalRunningEmptyText.Text = T("خواندن برنامه‌های در حال اجرا ناموفق بود. می‌توانید فایل بازی را مستقیم انتخاب کنید.", "Could not list running apps. Browse or drop a file directly.");
                ModalRunningEmptyText.Visibility = Visibility.Visible;
            });
        }
    }

    private void ModalCloseRunningBtn_Click(object sender, RoutedEventArgs e)
    {
        ModalRunningAppsPanel.Visibility = Visibility.Collapsed;
    }

    private static string? ExtractDroppedGamePath(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return null;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            return null;
        }

        foreach (var file in files)
        {
            string ext = System.IO.Path.GetExtension(file);
            if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
            {
                return file;
            }
        }

        foreach (var item in files)
        {
            if (Directory.Exists(item))
            {
                return item;
            }
        }

        return null;
    }

    private void GameDropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void GameScanView_Drop(object sender, DragEventArgs e)
    {
        string? dropped = ExtractDroppedGamePath(e);
        if (string.IsNullOrWhiteSpace(dropped))
        {
            GameScanStatusText.Text = T("لطفاً فایل اجرایی (.exe)، میانبر دسکتاپ (.lnk / .url) یا پوشه بازی را رها کنید.", "Please drop a game executable (.exe), shortcut (.lnk / .url), or folder.");
            GameScanStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusWarnBrush");
            return;
        }

        ShowGameModal(null, isSocial: false);
        ApplySmartAnalysis(dropped);
    }

    private void SocialScanView_Drop(object sender, DragEventArgs e)
    {
        string? dropped = ExtractDroppedGamePath(e);
        if (string.IsNullOrWhiteSpace(dropped))
        {
            SocialScanStatusText.Text = T("لطفاً فایل اجرایی (.exe)، میانبر دسکتاپ (.lnk / .url) یا پوشه برنامه را رها کنید.", "Please drop an app executable (.exe), shortcut (.lnk / .url), or folder.");
            SocialScanStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusWarnBrush");
            return;
        }

        ShowGameModal(null, isSocial: true);
        ApplySmartAnalysis(dropped);
    }

    private void ModalGame_Drop(object sender, DragEventArgs e)
    {
        string? dropped = ExtractDroppedGamePath(e);
        if (string.IsNullOrWhiteSpace(dropped))
        {
            SetModalSmartStatus(T("تنها فایل‌های اجرایی (.exe)، میانبر بازی (.lnk / .url) یا پوشه بازی پشتیبانی می‌شوند.", "Only executables (.exe), shortcuts (.lnk / .url), or folders are supported."), "StatusWarnBrush");
            return;
        }

        ModalRunningAppsPanel.Visibility = Visibility.Collapsed;
        ApplySmartAnalysis(dropped);
    }

    private void ModalSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        string name = ModalGameNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ModalValidationError.Text = _isSocialModalMode
                ? T("نام برنامه نمی‌تواند خالی باشد.", "App name cannot be empty.")
                : T("نام بازی نمی‌تواند خالی باشد.", "Game name cannot be empty.");
            ModalValidationError.Visibility = Visibility.Visible;
            return;
        }

        var (valid, rejected) = DomainListBuilder.ParseDomainList(ModalDomainsBox.Text);
        if (rejected.Count > 0)
        {
            SetModalAdvancedExpanded(true);
            ModalValidationError.Text = T($"دامنه‌های نامعتبر: {string.Join(", ", rejected)}", $"Invalid domains: {string.Join(", ", rejected)}");
            ModalValidationError.Visibility = Visibility.Visible;
            return;
        }

        string exePath = ModalGameExeBox.Text.Trim();
        bool isInstalled = !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath);

        if (_isSocialModalMode)
        {
            if (_editingGameId != null)
            {
                var existing = _socialApps.FirstOrDefault(s => string.Equals(s.Id, _editingGameId, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    existing.Name = name;
                    existing.ExecutablePath = exePath;
                    existing.Domains = valid;
                    existing.IsInstalled = isInstalled;
                }
            }
            else
            {
                var newSocial = new GameEntry
                {
                    Id = Guid.NewGuid().ToString("N")[..8],
                    Name = name,
                    ExecutablePath = exePath,
                    Domains = valid,
                    IsInstalled = isInstalled,
                    IsCustom = true
                };
                _socialApps.Add(newSocial);
                _settings.SelectedSocialIds.Add(newSocial.Id);
            }

            SettingsStore.SaveSocialApps(_socialApps);
            SyncSelectedSocialApps(persist: true);
            RefreshSocialList(SocialSearchBox.Text);
            if (_isSocialQuickSelectMode)
            {
                PopulateQuickSelect();
            }
            GameEditModal.Visibility = Visibility.Collapsed;
            return;
        }

        if (_editingGameId != null)
        {
            var existing = _games.FirstOrDefault(g => g.Id == _editingGameId);
            if (existing != null)
            {
                existing.Name = name;
                existing.ExecutablePath = exePath;
                existing.Domains = valid;
                existing.IsInstalled = isInstalled;
                SyncSelectedGames(persist: false);
            }
        }
        else
        {
            var newEntry = new GameEntry
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Name = name,
                ExecutablePath = exePath,
                Domains = valid,
                IsInstalled = isInstalled,
                IsCustom = true
            };
            _games.Add(newEntry);
            _settings.SelectedGameIds.Add(newEntry.Id);
        }

        SettingsStore.SaveGames(_games);
        SyncSelectedGames(persist: true);
        RefreshGamesList(GameSearchBox.Text);
        if (!_isSocialQuickSelectMode)
        {
            PopulateQuickSelect();
        }
        GameEditModal.Visibility = Visibility.Collapsed;
    }

    private void ModalCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        GameEditModal.Visibility = Visibility.Collapsed;
    }

    private void PopulateQuickSelect()
    {
        QuickSelectList.Children.Clear();
        string filter = QuickSelectSearchBox?.Text?.Trim() ?? string.Empty;
        var checkStyle = (Style)FindResource("XpCheckBoxStyle");

        QuickSelectMultiActions.Visibility = Visibility.Visible;
        QuickSelectConfirmBtn.Visibility = Visibility.Visible;
        QuickSelectCloseBtn.Content = T("بستن", "Close");

        if (_isSocialQuickSelectMode)
        {
            QuickSelectTitleText.Text = T("انتخاب همزمان شبکه‌های اجتماعی و API", "Select Social Apps & APIs");
            var selectedIds = new HashSet<string>(_settings.SelectedSocialIds, StringComparer.OrdinalIgnoreCase);

            IEnumerable<GameEntry> items = _socialApps;
            if (!string.IsNullOrWhiteSpace(filter))
            {
                items = items.Where(s => s.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                         || (s.Domains != null && s.Domains.Any(d => d.Contains(filter, StringComparison.OrdinalIgnoreCase))));
            }

            foreach (var social in items
                .OrderByDescending(s => selectedIds.Contains(s.Id))
                .ThenByDescending(s => s.IsInstalled))
            {
                AddQuickSelectCheckRow(social, selectedIds.Contains(social.Id), checkStyle, true);
            }
            return;
        }

        QuickSelectTitleText.Text = T("انتخاب همزمان بازی‌ها و لانچرها", "Select Games & Launchers");
        var selectedGameIds = new HashSet<string>(_settings.SelectedGameIds, StringComparer.OrdinalIgnoreCase);

        IEnumerable<GameEntry> gameItems = _games;
        if (!string.IsNullOrWhiteSpace(filter))
        {
            gameItems = gameItems.Where(g => g.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                                             || (g.Domains != null && g.Domains.Any(d => d.Contains(filter, StringComparison.OrdinalIgnoreCase))));
        }

        foreach (var game in gameItems
            .OrderByDescending(g => selectedGameIds.Contains(g.Id))
            .ThenByDescending(g => g.IsInstalled))
        {
            AddQuickSelectCheckRow(game, selectedGameIds.Contains(game.Id), checkStyle, false);
        }
    }

    private void AddQuickSelectCheckRow(GameEntry entry, bool isChecked, Style checkStyle, bool isSocial)
    {
        string label = entry.IsInstalled ? T($"{entry.Name} (نصب‌شده)", $"{entry.Name} (Installed)") : entry.Name;
        var capture = entry;

        var rowBorder = new Border
        {
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 2, 0, 2),
            Padding = new Thickness(10, 6, 10, 6),
            Cursor = Cursors.Hand
        };
        rowBorder.SetResourceReference(Border.BackgroundProperty, "ControlSurfaceBrush");
        rowBorder.SetResourceReference(Border.BorderBrushProperty, isChecked ? "StatusOkBrush" : "ControlBorderBrush");

        var cb = new CheckBox
        {
            Style = checkStyle,
            Content = label,
            IsChecked = isChecked,
            FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        cb.SetResourceReference(Control.FontFamilyProperty, "LalezarFont");

        void ApplyRowChecked(bool checkedState)
        {
            if (isSocial) SetSocialSelected(capture.Id, checkedState, persist: true);
            else SetGameSelected(capture.Id, checkedState, persist: true);
            rowBorder.SetResourceReference(Border.BorderBrushProperty, checkedState ? "StatusOkBrush" : "ControlBorderBrush");
        }

        cb.Checked += (_, _) => ApplyRowChecked(true);
        cb.Unchecked += (_, _) => ApplyRowChecked(false);
        rowBorder.MouseLeftButtonUp += (_, args) =>
        {
            if (args.OriginalSource is DependencyObject dep)
            {
                var curr = dep;
                while (curr != null && !ReferenceEquals(curr, rowBorder))
                {
                    if (curr is CheckBox)
                    {
                        return;
                    }
                    curr = VisualTreeHelper.GetParent(curr);
                }
            }
            cb.IsChecked = cb.IsChecked != true;
        };

        rowBorder.Child = cb;
        QuickSelectList.Children.Add(rowBorder);
    }

    private static string ExtractStrategyShortLabel(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return string.Empty;
        }

        int openParen = rawName.IndexOf('(');
        int closeParen = rawName.LastIndexOf(')');
        if (openParen >= 0 && closeParen > openParen + 1)
        {
            string inner = rawName.Substring(openParen + 1, closeParen - openParen - 1).Trim();
            if (inner.Length > 0)
            {
                return inner;
            }
        }

        return rawName.Trim();
    }

    private void ApplyStrategyBadge(string prefix, string rawStrategyName)
    {
        StrategyPrefixText.Text = prefix;
        string shortLabel = ExtractStrategyShortLabel(rawStrategyName);
        bool hasPersian = shortLabel.Any(ch => ch >= 0x0600 && ch <= 0x06FF);
        ActiveStrategyText.FlowDirection = hasPersian ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ActiveStrategyText.SetResourceReference(TextBlock.FontFamilyProperty, hasPersian ? "LalezarFont" : "NumericFont");
        ActiveStrategyText.Text = shortLabel;
    }

    private void ApplyStatusIndicators(string text, string brushKey)
    {
        var brush = (Brush)FindResource(brushKey);
        SidebarStatusLabel.Text = text;
        SidebarStatusLed.Fill = brush;
        MobileStatusLed.Fill = brush;
        MobileStatusLed.ToolTip = text;
        DrawerStatusLabel.Text = text;
        DrawerStatusLed.Fill = brush;
    }

    private void SetUiIdleState()
    {
        _connectedWarningDetail = null;
        HandControl.HandState = HandSnapState.Idle;
        StatusHeadlineText.Text = T("آماده اتصال", "Ready to connect");
        StatusSubLabel.Text = T("ترافیک بدون فیلترشکن است", "Traffic is direct (no VPN)");
        PingBadgeText.Text = "-- ms";
        ApplyStrategyBadge(T("پیشنهادی:", "Suggested:"), BypassCatalog.IranStrategies[0].Name);
        ApplyStatusIndicators(T("آماده اتصال", "Ready"), "StatusWarnBrush");
        DiscordToggle.IsEnabled = true;
        GameSelectorBtn.IsEnabled = true;
        SocialSelectorBtn.IsEnabled = true;
        UpdateGameRowsCanToggle(true);
        UpdateSocialRowsCanToggle(true);
        SetConfigsControlsEnabled(true);
        UpdateIdleStrategyBadgeForConfigs();
        UpdateTrayState(T("Beshkan - آماده اتصال", "Beshkan - Ready"), T("اتصال", "Connect"));
    }

    private void SetUiConnectingState(string strategyName)
    {
        _connectedWarningDetail = null;
        HandControl.HandState = HandSnapState.Connecting;
        StatusHeadlineText.Text = T("در حال اتصال...", "Connecting...");
        StatusSubLabel.Text = T($"آزمایش: {ExtractStrategyShortLabel(strategyName)}", $"Testing: {ExtractStrategyShortLabel(strategyName)}");
        ApplyStrategyBadge(T("در حال بررسی:", "Testing:"), strategyName);
        ApplyStatusIndicators(T("در حال اتصال...", "Connecting..."), "StatusWarnBrush");
        DiscordToggle.IsEnabled = false;
        GameSelectorBtn.IsEnabled = false;
        SocialSelectorBtn.IsEnabled = false;
        UpdateGameRowsCanToggle(false);
        UpdateSocialRowsCanToggle(false);
        SetConfigsControlsEnabled(false);
        UpdateTrayState(T("Beshkan - در حال اتصال...", "Beshkan - Connecting..."), T("انصراف", "Cancel"));
    }

    private void SetUiConnectedState(long latencyMs, string strategyName, string? warningDetail = null)
    {
        _lastLatencyMs = latencyMs;
        _connectedWarningDetail = string.IsNullOrWhiteSpace(warningDetail) ? null : warningDetail.Trim();
        bool hasWarning = _connectedWarningDetail != null;

        HandControl.HandState = HandSnapState.Connected;
        StatusHeadlineText.Text = hasWarning ? T("متصل با هشدار", "Connected (warning)") : T("متصل", "Connected");
        StatusSubLabel.Text = hasWarning ? _connectedWarningDetail! : T($"ترافیک فعال \u2022 {latencyMs} میلی‌ثانیه", $"Bypass active \u2022 {latencyMs} ms");
        PingBadgeText.Text = $"{latencyMs} ms";
        ApplyStrategyBadge(T("استراتژی:", "Strategy:"), strategyName);
        ApplyStatusIndicators(hasWarning ? T("متصل با هشدار", "Warning") : T("متصل", "Connected"), hasWarning ? "StatusWarnBrush" : "StatusOkBrush");
        DiscordToggle.IsEnabled = false;
        GameSelectorBtn.IsEnabled = false;
        SocialSelectorBtn.IsEnabled = false;
        UpdateGameRowsCanToggle(false);
        UpdateSocialRowsCanToggle(false);
        SetConfigsControlsEnabled(false);
        UpdateTrayState(
            hasWarning
                ? T($"Beshkan - متصل با هشدار ({latencyMs} ms)", $"Beshkan - Warning ({latencyMs} ms)")
                : T($"Beshkan - متصل ({latencyMs} ms)", $"Beshkan - Connected ({latencyMs} ms)"),
            T("قطع اتصال", "Disconnect"));
    }

    private void SetUiFailedState(string message)
    {
        _connectedWarningDetail = null;
        HandControl.HandState = HandSnapState.Failed;
        StatusHeadlineText.Text = T("اتصال ناموفق", "Connection failed");
        StatusSubLabel.Text = message;
        ApplyStatusIndicators(T("خطا", "Error"), "StatusFailBrush");
        DiscordToggle.IsEnabled = true;
        GameSelectorBtn.IsEnabled = true;
        SocialSelectorBtn.IsEnabled = true;
        UpdateGameRowsCanToggle(true);
        UpdateSocialRowsCanToggle(true);
        SetConfigsControlsEnabled(true);
        UpdateTrayState(T("Beshkan - خطا در اتصال", "Beshkan - Error"), T("تلاش مجدد", "Retry"));
    }

    private void UpdatePingBadge(long latencyMs)
    {
        _lastLatencyMs = latencyMs;
        PingBadgeText.Text = $"{latencyMs} ms";
        if (string.IsNullOrWhiteSpace(_connectedWarningDetail))
        {
            StatusSubLabel.Text = T($"ترافیک فعال \u2022 {latencyMs} میلی‌ثانیه", $"Bypass active \u2022 {latencyMs} ms");
            UpdateTrayState(T($"Beshkan - متصل ({latencyMs} ms)", $"Beshkan - Connected ({latencyMs} ms)"), T("قطع اتصال", "Disconnect"));
        }
        else
        {
            StatusSubLabel.Text = _connectedWarningDetail;
            UpdateTrayState(T($"Beshkan - متصل با هشدار ({latencyMs} ms)", $"Beshkan - Warning ({latencyMs} ms)"), T("قطع اتصال", "Disconnect"));
        }
    }

    private string _lastExportSyncCode = string.Empty;

    private void SyncMobileBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var customEntries = _games.Concat(_socialApps).Where(x => x.IsCustom).ToList();
            var profile = ProfileSyncService.FromSettings(_settings, customEntries);
            _lastExportSyncCode = ProfileSyncService.EncodeCompact(profile);
            try
            {
                SyncQrImage.Source = QrCodeEncoder.RenderBitmap(_lastExportSyncCode, scale: 6, quietZone: 3);
                SyncQrImage.Visibility = Visibility.Visible;
                SyncStatusText.Visibility = Visibility.Collapsed;
            }
            catch (InvalidOperationException)
            {
                SyncQrImage.Source = null;
                SyncQrImage.Visibility = Visibility.Collapsed;
                SyncStatusText.Foreground = (Brush)FindResource("StatusWarnBrush");
                SyncStatusText.Text = T(
                    "حجم پروفایل و کانفیگ‌ها از ظرفیت QR بیشتر است؛ از «کپی کد» یا «ذخیره JSON» استفاده کنید.",
                    "Profile with configs exceeds QR capacity; use Copy Code or Save JSON instead.");
                SyncStatusText.Visibility = Visibility.Visible;
            }
            SyncImportCodeBox.Text = string.Empty;
        }
        catch (Exception ex)
        {
            SyncStatusText.Foreground = (Brush)FindResource("StatusFailBrush");
            SyncStatusText.Text = ex.Message;
            SyncStatusText.Visibility = Visibility.Visible;
        }
        SyncModal.Visibility = Visibility.Visible;
    }

    private void CloseSyncModal_Click(object sender, RoutedEventArgs e)
    {
        SyncModal.Visibility = Visibility.Collapsed;
    }

    private void SyncCopyCodeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_lastExportSyncCode))
        {
            return;
        }
        Clipboard.SetText(_lastExportSyncCode);
        SyncStatusText.Foreground = (Brush)FindResource("StatusOkBrush");
        SyncStatusText.Text = T("کد همگام‌سازی در کلیپ‌بورد کپی شد.", "Sync code copied to clipboard.");
        SyncStatusText.Visibility = Visibility.Visible;
    }

    private void SyncExportJsonBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            FileName = "beshkan-profile.json",
            Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }
        var customEntries = _games.Concat(_socialApps).Where(x => x.IsCustom).ToList();
        var profile = ProfileSyncService.FromSettings(_settings, customEntries);
        File.WriteAllText(dlg.FileName, ProfileSyncService.ToJson(profile), new System.Text.UTF8Encoding(false));
        SyncStatusText.Foreground = (Brush)FindResource("StatusOkBrush");
        SyncStatusText.Text = T("فایل پروفایل ذخیره شد.", "Profile JSON saved.");
        SyncStatusText.Visibility = Visibility.Visible;
    }

    private void SyncImportJsonBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "JSON Files (*.json)|*.json|Text Files (*.txt)|*.txt|All Files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }
        ApplySyncPayload(File.ReadAllText(dlg.FileName, System.Text.Encoding.UTF8));
    }

    private void SyncApplyCodeBtn_Click(object sender, RoutedEventArgs e)
    {
        ApplySyncPayload(SyncImportCodeBox.Text);
    }

    private void ApplySyncPayload(string raw)
    {
        var profile = ProfileSyncService.Decode(raw);
        if (profile == null)
        {
            SyncStatusText.Foreground = (Brush)FindResource("StatusFailBrush");
            SyncStatusText.Text = T("کد یا فایل همگام‌سازی نامعتبر است.", "Invalid sync code or JSON.");
            SyncStatusText.Visibility = Visibility.Visible;
            return;
        }

        ProfileSyncService.ApplyToSettings(profile, _settings);
        SettingsStore.SaveSettings(_settings);

        if (profile.CustomDomains.Count > 0)
        {
            var existing = new HashSet<string>(_games.SelectMany(g => g.Domains), StringComparer.OrdinalIgnoreCase);
            var added = profile.CustomDomains
                .Select(DomainListBuilder.NormalizeDomain)
                .Where(d => d != null && existing.Add(d))
                .Cast<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (added.Count > 0)
            {
                _games.Add(new GameEntry
                {
                    Id = $"sync-{Guid.NewGuid().ToString("N")[..6]}",
                    Name = "Synced Domains",
                    Domains = added,
                    IsCustom = true
                });
                SettingsStore.SaveGames(_games);
            }
        }

        ThemeManager.ApplyTheme(Application.Current.Resources, _settings);
        if (ThemePalette.TryParseHex(_settings.HandSkinHex, out var skin))
        {
            HandControl.SkinColor = skin;
        }
        DiscordToggle.IsChecked = _settings.DiscordEnabled;
        SoundEnabledCheckBox.IsChecked = _settings.SoundEnabled;
        _suppressThemeModeEvent = true;
        ThemeLightRadio.IsChecked = _settings.ThemeMode == BeshkanThemeMode.Light;
        ThemeDarkRadio.IsChecked = _settings.ThemeMode == BeshkanThemeMode.Dark;
        ThemeCustomRadio.IsChecked = _settings.ThemeMode == BeshkanThemeMode.Custom;
        _suppressThemeModeEvent = false;
        PopulateFontFamilyCombo();
        SyncLanguageAndFontControls();
        ApplyLanguage(refreshLists: true);
        UpdatePresetSelectionHighlight();
        SyncColorWheelToActiveSlot();
        SyncConfigsControls();
        UpdateResponsiveLayout();

        var customEntries = _games.Concat(_socialApps).Where(x => x.IsCustom).ToList();
        var updatedProfile = ProfileSyncService.FromSettings(_settings, customEntries);
        _lastExportSyncCode = ProfileSyncService.EncodeCompact(updatedProfile);
        try
        {
            SyncQrImage.Source = QrCodeEncoder.RenderBitmap(_lastExportSyncCode, scale: 6, quietZone: 3);
            SyncQrImage.Visibility = Visibility.Visible;
            SyncStatusText.Foreground = (Brush)FindResource("StatusOkBrush");
            SyncStatusText.Text = T("تنظیمات و کانفیگ‌ها با موفقیت همگام‌سازی شد!", "Settings and configs synced successfully!");
        }
        catch (InvalidOperationException)
        {
            SyncQrImage.Source = null;
            SyncQrImage.Visibility = Visibility.Collapsed;
            SyncStatusText.Foreground = (Brush)FindResource("StatusOkBrush");
            SyncStatusText.Text = T(
                "تنظیمات و کانفیگ‌ها همگام شدند (برای انتقال مجدد از کپی کد یا JSON استفاده کنید).",
                "Settings and configs synced (use Copy Code or JSON to re-export).");
        }
        SyncStatusText.Visibility = Visibility.Visible;
    }
}
