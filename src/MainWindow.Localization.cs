namespace Beshkan;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Beshkan.Services;

public partial class MainWindow
{
    private static readonly FontFamily PersianUiFont = new(new Uri("pack://application:,,,/Beshkan;component/Assets/Fonts/"), "./#Lalezar");
    private static readonly FontFamily EnglishUiFont = new("Segoe UI, Tahoma");

    private static readonly string[] PreferredPersianFonts =
    [
        "Vazirmatn", "Vazir", "IRANSansX", "IRANSans", "Yekan Bakh", "IranYekan",
        "B Yekan", "B Nazanin", "B Mitra", "Sahel", "Shabnam", "Samim", "Estedad", "Dana"
    ];

    private static readonly string[] PreferredStandardFonts =
    [
        "Segoe UI", "Tahoma", "Arial", "Calibri", "Verdana", "Trebuchet MS",
        "Georgia", "Cambria", "Times New Roman", "Consolas"
    ];

    private static readonly HashSet<string> ExcludedSystemFonts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Wingdings", "Wingdings 2", "Wingdings 3", "Webdings", "Symbol",
        "Marlett", "MT Extra", "MS Outlook", "MS Reference Specialty",
        "Segoe MDL2 Assets", "Segoe Fluent Icons", "Segoe UI Symbol",
        "Segoe UI Emoji", "HoloLens MDL2 Assets", "Bookshelf Symbol 7"
    };

    private bool _suppressLocaleEvents;

    private bool IsEnglish => string.Equals(_settings.Language, "en", StringComparison.OrdinalIgnoreCase);

    private string T(string fa, string en) => IsEnglish ? en : fa;

    private static Dictionary<string, FontFamily> GetInstalledFontMap()
    {
        var map = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        foreach (var ff in Fonts.SystemFontFamilies)
        {
            string source = (ff.Source ?? string.Empty).Trim();
            if (source.Length == 0 || source.StartsWith("@", StringComparison.Ordinal))
            {
                continue;
            }
            if (!map.ContainsKey(source))
            {
                map[source] = ff;
            }
        }
        return map;
    }

    private FontFamily ResolveActiveFontFamily()
    {
        string selected = (_settings.FontFamilyName ?? string.Empty).Trim();
        if (selected.Length == 0)
        {
            return IsEnglish ? EnglishUiFont : PersianUiFont;
        }
        if (string.Equals(selected, "Lalezar", StringComparison.OrdinalIgnoreCase))
        {
            return PersianUiFont;
        }

        var installed = GetInstalledFontMap();
        if (installed.ContainsKey(selected))
        {
            string matchedName = installed.Keys.First(k => string.Equals(k, selected, StringComparison.OrdinalIgnoreCase));
            return new FontFamily($"{matchedName}, Segoe UI, Tahoma");
        }

        return IsEnglish ? EnglishUiFont : PersianUiFont;
    }

    private void ApplyTypography()
    {
        Application.Current.Resources["LalezarFont"] = ResolveActiveFontFamily();
        ApplyFontScale();
    }

    private void PopulateFontFamilyCombo()
    {
        if (FontFamilyCombo == null)
        {
            return;
        }

        _suppressLocaleEvents = true;
        try
        {
            FontFamilyCombo.Items.Clear();
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            FontFamilyCombo.Items.Add(new ComboBoxItem
            {
                Tag = string.Empty,
                Content = T("خودکار (پیش‌فرض زبان)", "Auto (Language Default)"),
                FontFamily = IsEnglish ? EnglishUiFont : PersianUiFont
            });
            added.Add(string.Empty);

            FontFamilyCombo.Items.Add(new ComboBoxItem
            {
                Tag = "Lalezar",
                Content = T("Lalezar (فونت اصلی بشکن)", "Lalezar (Beshkan Default)"),
                FontFamily = PersianUiFont
            });
            added.Add("Lalezar");

            var installed = GetInstalledFontMap();

            void TryAddFont(string fontName)
            {
                if (!installed.ContainsKey(fontName) || ExcludedSystemFonts.Contains(fontName) || added.Contains(fontName))
                {
                    return;
                }
                string exactName = installed.Keys.First(k => string.Equals(k, fontName, StringComparison.OrdinalIgnoreCase));
                if (!added.Add(exactName))
                {
                    return;
                }
                FontFamilyCombo.Items.Add(new ComboBoxItem
                {
                    Tag = exactName,
                    Content = exactName,
                    FontFamily = new FontFamily($"{exactName}, Segoe UI, Tahoma")
                });
            }

            foreach (string name in PreferredPersianFonts)
            {
                TryAddFont(name);
            }

            foreach (string name in PreferredStandardFonts)
            {
                TryAddFont(name);
            }

            foreach (string name in installed.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                TryAddFont(name);
            }

            string target = (_settings.FontFamilyName ?? string.Empty).Trim();
            int selectedIndex = 0;
            for (int i = 0; i < FontFamilyCombo.Items.Count; i++)
            {
                if (FontFamilyCombo.Items[i] is ComboBoxItem item &&
                    item.Tag is string tag &&
                    string.Equals(tag, target, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIndex = i;
                    break;
                }
            }
            FontFamilyCombo.SelectedIndex = selectedIndex;
        }
        finally
        {
            _suppressLocaleEvents = false;
        }
    }

    private void ApplyFontScale()
    {
        double scale = double.IsNaN(_settings.FontScale) || double.IsInfinity(_settings.FontScale) || _settings.FontScale <= 0
            ? 1.0
            : Math.Clamp(_settings.FontScale, 0.80, 1.35);

        if (MainShellHost != null)
        {
            MainShellHost.LayoutTransform = Math.Abs(scale - 1.0) < 0.005
                ? Transform.Identity
                : new ScaleTransform(scale, scale);
        }

        if (FontScaleValueText != null)
        {
            FontScaleValueText.Text = $"{Math.Round(scale * 100)}%";
        }
    }

    private void ApplyShellDirection()
    {
        if (DesktopSidebar == null || MainContentContainer == null || ShellCol0 == null || ShellCol1 == null)
        {
            return;
        }

        bool en = IsEnglish;
        FlowDirection dir = en ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;

        DesktopSidebar.FlowDirection = dir;
        if (MobileDrawerPanel != null)
        {
            MobileDrawerPanel.FlowDirection = dir;
            MobileDrawerPanel.HorizontalAlignment = en ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            MobileDrawerPanel.BorderThickness = en ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
            if (!_isDrawerOpen && MobileDrawerTranslate != null)
            {
                MobileDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                MobileDrawerTranslate.X = en ? -220 : 220;
            }
        }

        if (DrawerHeaderGrid != null)
        {
            DrawerHeaderGrid.FlowDirection = dir;
        }

        if (_isDrawerMode)
        {
            if (en)
            {
                Grid.SetColumn(DesktopSidebar, 0);
                Grid.SetColumn(MainContentContainer, 1);
                ShellCol0.Width = new GridLength(0);
                ShellCol1.Width = new GridLength(1, GridUnitType.Star);
            }
            else
            {
                Grid.SetColumn(MainContentContainer, 0);
                Grid.SetColumn(DesktopSidebar, 1);
                ShellCol0.Width = new GridLength(1, GridUnitType.Star);
                ShellCol1.Width = new GridLength(0);
            }
        }
        else
        {
            if (en)
            {
                Grid.SetColumn(DesktopSidebar, 0);
                Grid.SetColumn(MainContentContainer, 1);
                ShellCol0.Width = new GridLength(190);
                ShellCol1.Width = new GridLength(1, GridUnitType.Star);
                DesktopSidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            }
            else
            {
                Grid.SetColumn(MainContentContainer, 0);
                Grid.SetColumn(DesktopSidebar, 1);
                ShellCol0.Width = new GridLength(1, GridUnitType.Star);
                ShellCol1.Width = new GridLength(190);
                DesktopSidebar.BorderThickness = new Thickness(1, 0, 0, 0);
            }
        }

        if (GameSelectorInnerGrid != null) GameSelectorInnerGrid.FlowDirection = dir;
        if (SocialSelectorInnerGrid != null) SocialSelectorInnerGrid.FlowDirection = dir;
        if (DiscordPanel != null) DiscordPanel.FlowDirection = dir;
        if (GameScanActionsPanel != null)
        {
            GameScanActionsPanel.FlowDirection = dir;
            GameScanActionsPanel.HorizontalAlignment = IsCompactLayout
                ? HorizontalAlignment.Stretch
                : (en ? HorizontalAlignment.Left : HorizontalAlignment.Right);
        }
        if (SocialScanActionsPanel != null)
        {
            SocialScanActionsPanel.FlowDirection = dir;
            SocialScanActionsPanel.HorizontalAlignment = IsCompactLayout
                ? HorizontalAlignment.Stretch
                : (en ? HorizontalAlignment.Left : HorizontalAlignment.Right);
        }
        if (ModalGameNameBox != null) ModalGameNameBox.FlowDirection = dir;
    }

    private void SyncLanguageAndFontControls()
    {
        _suppressLocaleEvents = true;
        try
        {
            if (LangEnRadio != null && LangFaRadio != null)
            {
                LangEnRadio.IsChecked = IsEnglish;
                LangFaRadio.IsChecked = !IsEnglish;
            }

            double s = double.IsNaN(_settings.FontScale) || double.IsInfinity(_settings.FontScale) || _settings.FontScale <= 0
                ? 1.0
                : Math.Clamp(_settings.FontScale, 0.80, 1.35);

            if (FontSmallRadio != null && FontNormalRadio != null && FontLargeRadio != null && FontXLargeRadio != null)
            {
                FontSmallRadio.IsChecked = Math.Abs(s - 0.90) < 0.005;
                FontNormalRadio.IsChecked = Math.Abs(s - 1.00) < 0.005;
                FontLargeRadio.IsChecked = Math.Abs(s - 1.10) < 0.005;
                FontXLargeRadio.IsChecked = Math.Abs(s - 1.20) < 0.005;
            }

            if (FontScaleSlider != null)
            {
                FontScaleSlider.Value = Math.Round(s, 2);
            }

            if (FontScaleValueText != null)
            {
                FontScaleValueText.Text = $"{Math.Round(s * 100)}%";
            }

            if (FontFamilyCombo != null && FontFamilyCombo.Items.Count > 0)
            {
                string target = (_settings.FontFamilyName ?? string.Empty).Trim();
                int selectedIndex = 0;
                for (int i = 0; i < FontFamilyCombo.Items.Count; i++)
                {
                    if (FontFamilyCombo.Items[i] is ComboBoxItem item &&
                        item.Tag is string tag &&
                        string.Equals(tag, target, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }
                FontFamilyCombo.SelectedIndex = selectedIndex;
            }
        }
        finally
        {
            _suppressLocaleEvents = false;
        }
    }

    private void LanguageRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppressLocaleEvents || !IsLoaded)
        {
            return;
        }

        _settings.Language = LangEnRadio.IsChecked == true ? "en" : "fa";
        SettingsStore.SaveSettings(_settings);
        ApplyLanguage(refreshLists: true);
        UpdateResponsiveLayout();
    }

    private void SetFontScaleValue(double next)
    {
        double clamped = double.IsNaN(next) || double.IsInfinity(next)
            ? 1.0
            : Math.Clamp(Math.Round(next, 2), 0.80, 1.35);

        _settings.FontScale = clamped;
        SettingsStore.SaveSettings(_settings);
        SyncLanguageAndFontControls();
        ApplyFontScale();
        UpdateResponsiveLayout();
    }

    private void FontSizeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppressLocaleEvents || !IsLoaded)
        {
            return;
        }

        double next = 1.0;
        if (FontSmallRadio.IsChecked == true) next = 0.90;
        else if (FontNormalRadio.IsChecked == true) next = 1.00;
        else if (FontLargeRadio.IsChecked == true) next = 1.10;
        else if (FontXLargeRadio.IsChecked == true) next = 1.20;

        SetFontScaleValue(next);
    }

    private void FontScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressLocaleEvents || !IsLoaded)
        {
            return;
        }

        SetFontScaleValue(e.NewValue);
    }

    private void FontSizeDownBtn_Click(object sender, RoutedEventArgs e)
    {
        SetFontScaleValue(_settings.FontScale - 0.05);
    }

    private void FontSizeUpBtn_Click(object sender, RoutedEventArgs e)
    {
        SetFontScaleValue(_settings.FontScale + 0.05);
    }

    private void FontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressLocaleEvents || !IsLoaded)
        {
            return;
        }

        string next = FontFamilyCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag
            ? tag
            : string.Empty;

        _settings.FontFamilyName = next;
        SettingsStore.SaveSettings(_settings);
        ApplyTypography();
        UpdateResponsiveLayout();
    }

    private void ResetFontBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.FontFamilyName = string.Empty;
        _settings.FontScale = 1.0;
        SettingsStore.SaveSettings(_settings);
        SyncLanguageAndFontControls();
        ApplyTypography();
        UpdateResponsiveLayout();
    }

    private void ApplyLanguage(bool refreshLists = true)
    {
        bool en = IsEnglish;
        FlowDirection dir = en ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;

        ApplyTypography();
        PopulateFontFamilyCombo();

        Title = en ? "Beshkan" : "بشکن | Beshkan";
        if (TitleBarText != null)
        {
            TitleBarText.Text = en ? "Beshkan" : "بشکن | Beshkan";
        }

        if (NavConnectText != null) NavConnectText.Text = T("اتصال", "Connect");
        if (NavScanText != null) NavScanText.Text = T("اسکن گیم", "Game Scan");
        if (NavSocialText != null) NavSocialText.Text = T("شبکه اجتماعی", "Social & API");
        if (NavConfigsText != null) NavConfigsText.Text = T("کانفیگ‌ها", "Configs");
        if (NavSettingsText != null) NavSettingsText.Text = T("تنظیمات", "Settings");

        if (DrawerConnectText != null) DrawerConnectText.Text = T("اتصال", "Connect");
        if (DrawerScanText != null) DrawerScanText.Text = T("اسکن گیم", "Game Scan");
        if (DrawerSocialText != null) DrawerSocialText.Text = T("شبکه اجتماعی", "Social & API");
        if (DrawerConfigsText != null) DrawerConfigsText.Text = T("کانفیگ‌ها", "Configs");
        if (DrawerSettingsText != null) DrawerSettingsText.Text = T("تنظیمات", "Settings");
        if (DrawerTitleText != null) DrawerTitleText.Text = T("منوی بشکن", "Beshkan Menu");

        UpdateMobileViewTitle(_activeViewIndex);

        if (MobileHeaderGrid != null) MobileHeaderGrid.FlowDirection = dir;
        if (StatusPillsPanel != null) StatusPillsPanel.FlowDirection = dir;
        if (PingPillPanel != null) PingPillPanel.FlowDirection = dir;
        if (StrategyPillPanel != null) StrategyPillPanel.FlowDirection = dir;
        if (DiscordLabelText != null) DiscordLabelText.Text = T("دیسکورد", "Discord");
        if (PingLabelText != null)
        {
            PingLabelText.Text = T("پینگ:", "Ping:");
            PingLabelText.Margin = new Thickness(0, 0, 6, 0);
        }

        if (StatusHeadlineText != null) StatusHeadlineText.FlowDirection = dir;
        if (StatusSubLabel != null) StatusSubLabel.FlowDirection = dir;
        if (SidebarStatusLabel != null) SidebarStatusLabel.FlowDirection = dir;
        if (DrawerStatusLabel != null) DrawerStatusLabel.FlowDirection = dir;

        if (GameSearchBox != null) GameSearchBox.FlowDirection = dir;
        if (GameSearchWatermark != null)
        {
            GameSearchWatermark.Text = T("جستجوی بازی...", "Search games...");
            GameSearchWatermark.FlowDirection = dir;
            GameSearchWatermark.HorizontalAlignment = en ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            GameSearchWatermark.Margin = en ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0);
        }

        if (SelectAllGamesBtn != null) SelectAllGamesBtn.Content = T("انتخاب همه", "Select All");
        if (ClearAllGamesBtn != null) ClearAllGamesBtn.Content = T("لغو همه", "Clear All");
        if (ScanGamesBtn != null) ScanGamesBtn.Content = T("اسکن هوشمند", "Smart Scan");
        if (AddGameBtn != null) AddGameBtn.Content = T("+ افزودن بازی", "+ Add Game");

        if (SocialSearchBox != null) SocialSearchBox.FlowDirection = dir;
        if (SocialSearchWatermark != null)
        {
            SocialSearchWatermark.Text = T("جستجوی شبکه اجتماعی...", "Search apps & APIs...");
            SocialSearchWatermark.FlowDirection = dir;
            SocialSearchWatermark.HorizontalAlignment = en ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            SocialSearchWatermark.Margin = en ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0);
        }

        if (SelectAllSocialBtn != null) SelectAllSocialBtn.Content = T("انتخاب همه", "Select All");
        if (ClearAllSocialBtn != null) ClearAllSocialBtn.Content = T("لغو همه", "Clear All");
        if (ScanSocialBtn != null) ScanSocialBtn.Content = T("اسکن برنامه‌ها", "Scan Apps");
        if (AddSocialBtn != null) AddSocialBtn.Content = T("+ افزودن برنامه", "+ Add App");
        if (TelegramProxyBtn != null)
        {
            TelegramProxyBtn.Content = T("پروکسی تلگرام (1080)", "Telegram Proxy (1080)");
            TelegramProxyBtn.ToolTip = T(
                "تنظیم خودکار پروکسی محلی SOCKS5 در تلگرام دسکتاپ",
                "Configure local SOCKS5 proxy (127.0.0.1:1080) in Telegram Desktop");
        }

        if (SettingsStackPanel != null) SettingsStackPanel.FlowDirection = dir;
        if (ThemeGroupBox != null) ThemeGroupBox.Header = T("حالت پوسته و تم‌های آماده", "Theme & Presets");
        if (ThemeLightRadio != null) ThemeLightRadio.Content = T("لایت مود (XP Luna)", "Light (XP Luna)");
        if (ThemeDarkRadio != null) ThemeDarkRadio.Content = T("دارک مود (XP Royale)", "Dark (XP Royale)");
        if (ThemeCustomRadio != null) ThemeCustomRadio.Content = T("شخصی‌سازی‌شده", "Custom");
        if (ResetThemeBtn != null) ResetThemeBtn.Content = T("بازگشت به پیش‌فرض", "Reset Default");
        if (SuggestedThemesLabel != null) SuggestedThemesLabel.Text = T("تم‌های آماده پیشنهادی:", "Suggested themes:");

        if (ColorsGroupBox != null) ColorsGroupBox.Header = T("رنگ‌های پوسته و دست", "Palette & Hand Color");
        if (ChipTitleBarText != null) ChipTitleBarText.Text = T("نوار عنوان", "Title Bar");
        if (ChipMainBgText != null) ChipMainBgText.Text = T("پس‌زمینه اصلی", "Background");
        if (ChipSidebarText != null) ChipSidebarText.Text = T("منوی راست", "Sidebar");
        if (ChipControlSurfaceText != null) ChipControlSurfaceText.Text = T("کارت‌ها و دکمه‌ها", "Cards & Buttons");
        if (ChipAccentText != null) ChipAccentText.Text = T("رنگ تاکیدی / متن", "Accent / Text");
        if (ChipHandSkinText != null) ChipHandSkinText.Text = T("رنگ دلخواه دست", "Hand Color");

        if (SkinWhiteText != null) SkinWhiteText.Text = T("سفید", "White");
        if (SkinYellowText != null) SkinYellowText.Text = T("زرد", "Yellow");
        if (SkinLightText != null) SkinLightText.Text = T("روشن", "Light");
        if (SkinWarmText != null) SkinWarmText.Text = T("گندمی", "Warm");
        if (SkinTanText != null) SkinTanText.Text = T("برنزه", "Tan");
        if (SkinBrownText != null) SkinBrownText.Text = T("سبزه", "Brown");
        if (SkinDarkText != null) SkinDarkText.Text = T("تیره", "Dark");

        if (LangFontGroupBox != null) LangFontGroupBox.Header = T("زبان و تنظیمات فونت", "Language & Typography");
        if (LanguageLabelText != null) LanguageLabelText.Text = T("زبان برنامه:", "Language:");
        if (FontFamilyLabelText != null) FontFamilyLabelText.Text = T("نوع فونت:", "Font family:");
        if (ResetFontBtn != null) ResetFontBtn.Content = T("پیش‌فرض فونت", "Reset Font");
        if (FontSizeLabelText != null) FontSizeLabelText.Text = T("اندازه فونت:", "Font size:");
        if (FontSmallRadio != null) FontSmallRadio.Content = T("کوچک", "Small");
        if (FontNormalRadio != null) FontNormalRadio.Content = T("عادی", "Normal");
        if (FontLargeRadio != null) FontLargeRadio.Content = T("بزرگ", "Large");
        if (FontXLargeRadio != null) FontXLargeRadio.Content = T("خیلی بزرگ", "XL");
        if (FontCustomSizeLabelText != null) FontCustomSizeLabelText.Text = T("مقیاس دلخواه:", "Custom scale:");
        if (FontPreviewText != null)
        {
            FontPreviewText.Text = T(
                "پیش‌نمایش فونت: بشکن — اتصال سریع، سبک و بدون فیلترشکن (123)",
                "Font preview: Beshkan — fast, lightweight DPI bypass (123)");
        }

        if (BehaviorGroupBox != null) BehaviorGroupBox.Header = T("تنظیمات اجرایی", "Behavior");
        if (MinimizeToTrayCheckBox != null) MinimizeToTrayCheckBox.Content = T("کوچک‌سازی در System Tray", "Minimize to System Tray");
        if (SoundEnabledCheckBox != null) SoundEnabledCheckBox.Content = T("پخش صدای بشکن هنگام اتصال موفق", "Play snap sound on connect");
        if (SyncMobileBtn != null) SyncMobileBtn.Content = T("سینک موبایل", "Mobile Sync");
        if (ViewLogBtn != null) ViewLogBtn.Content = T("مشاهده لاگ", "View Log");
        if (PrivacyBtn != null) PrivacyBtn.Content = T("حریم خصوصی", "Privacy & Security");
        if (CheckUpdateBtn != null) CheckUpdateBtn.Content = T("بررسی آپدیت", "Check Updates");
        if (LogModalCard != null) LogModalCard.FlowDirection = dir;
        if (LogModalTitleText != null) LogModalTitleText.Text = T("لاگ اتصال و خطایابی", "Connection & Diagnostic Log");
        if (CopyLogBtn != null) CopyLogBtn.Content = T("کپی لاگ", "Copy Log");
        if (CloseLogBtn != null) CloseLogBtn.Content = T("بستن", "Close");
        if (SyncModalCard != null) SyncModalCard.FlowDirection = dir;
        if (SyncTitleText != null) SyncTitleText.Text = T("همگام‌سازی با نسخه اندروید (QR / JSON)", "Sync with Android (QR / JSON)");
        if (SyncCopyCodeBtn != null) SyncCopyCodeBtn.Content = T("کپی کد", "Copy Code");
        if (SyncExportJsonBtn != null) SyncExportJsonBtn.Content = T("ذخیره JSON", "Save JSON");
        if (SyncImportJsonBtn != null) SyncImportJsonBtn.Content = T("وارد کردن JSON", "Import JSON");
        if (SyncPasteLabelText != null) SyncPasteLabelText.Text = T(
            "یا کد همگام‌سازی (BSK1:...) / JSON را از موبایل پیست کنید:",
            "Or paste a BSK1:... sync code / JSON from Android:");
        if (SyncApplyCodeBtn != null) SyncApplyCodeBtn.Content = T("اعمال کد", "Apply Code");
        if (SyncCloseBtn != null) SyncCloseBtn.Content = T("بستن", "Close");

        if (QuickSelectCard != null) QuickSelectCard.FlowDirection = dir;
        if (QuickSelectSearchBox != null) QuickSelectSearchBox.FlowDirection = dir;
        if (QuickSelectSearchWatermark != null)
        {
            QuickSelectSearchWatermark.Text = T("جستجو...", "Search...");
            QuickSelectSearchWatermark.FlowDirection = dir;
            QuickSelectSearchWatermark.HorizontalAlignment = en ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            QuickSelectSearchWatermark.Margin = en ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0);
        }
        if (QuickSelectAllBtn != null) QuickSelectAllBtn.Content = T("انتخاب همه", "Select All");
        if (QuickSelectNoneBtn != null) QuickSelectNoneBtn.Content = T("پاک کردن همه", "Clear All");
        if (QuickSelectConfirmBtn != null) QuickSelectConfirmBtn.Content = T("تایید و بستن", "Done");
        if (QuickSelectCloseBtn != null) QuickSelectCloseBtn.Content = T("بستن", "Close");

        if (GameEditModalCard != null) GameEditModalCard.FlowDirection = dir;
        if (ModalPickRunningBtn != null) ModalPickRunningBtn.Content = T("انتخاب از برنامه‌های در حال اجرا", "Pick from running apps");
        if (ModalQuickLinkPromptText != null)
        {
            ModalQuickLinkPromptText.Text = T(
                "یا نام برنامه / لینک سایت را بنویسید (مثال: chatgpt یا https://example.com):",
                "Or type an app name / URL (e.g. chatgpt or https://example.com):");
        }
        if (ModalQuickResolveBtn != null) ModalQuickResolveBtn.Content = T("تشخیص هوشمند", "Smart Detect");
        if (ModalRunningHeaderText != null) ModalRunningHeaderText.Text = T("برنامه‌ها و بازی‌های باز روی سیستم:", "Running apps & games:");
        if (ModalRunningCloseBtn != null) ModalRunningCloseBtn.Content = T("بستن", "Close");
        if (ModalExePathPromptText != null) ModalExePathPromptText.Text = T("مسیر فایل اجرایی (.exe) یا میانبر (اختیاری):", "Executable (.exe) or shortcut path (optional):");
        if (ModalDomainsPromptText != null) ModalDomainsPromptText.Text = T("دامنه‌ها (اختیاری — برای کاربران حرفه‌ای، با خط جدید یا کاما جدا کنید):", "Domains (optional — advanced, separate with newline or comma):");
        if (ModalSaveBtn != null) ModalSaveBtn.Content = T("ذخیره", "Save");
        if (ModalCancelBtn != null) ModalCancelBtn.Content = T("انصراف", "Cancel");

        if (PrivacyModalCard != null) PrivacyModalCard.FlowDirection = dir;
        if (PrivacyTitleText != null) PrivacyTitleText.Text = T("امنیت و شفافیت فنی در بشکن", "Privacy & Technical Transparency");
        if (PrivacyBullet1Text != null) PrivacyBullet1Text.Text = T(
            "• عدم ثبت گزارش (Zero Telemetry): هیچ آماری از فعالیت‌های شما جمع‌آوری نمی‌شود.",
            "• Zero Telemetry: No usage analytics or personal data is ever collected or sent.");
        if (PrivacyBullet2Text != null) PrivacyBullet2Text.Text = T(
            "• درایور WinDivert: فیلتر بسته فقط در زمان فعال‌بودن تونل روشن است و با قطع اتصال یا بستن برنامه متوقف و حذف می‌شود.",
            "• WinDivert Driver: Packet filtering only runs while connected and stops cleanly when you disconnect or close Beshkan.");
        if (PrivacyBullet3Text != null) PrivacyBullet3Text.Text = T(
            "• پروکسی PAC محلی: روی درگاه 127.0.0.1:1085 فعال شده و فقط ترافیک دیسکورد و بازی انتخابی را هدایت می‌کند؛ وب‌گردی و سایر نرم‌افزارها مستقیماً و بدون تغییر عبور می‌کنند.",
            "• Local PAC Proxy: Served on 127.0.0.1:1085 for your selected apps only; all other traffic connects directly.");
        if (PrivacyBullet4Text != null) PrivacyBullet4Text.Text = T(
            "• معماری خالص: ساخته‌شده بر بستر رسمی .NET 10 مایکروسافت بدون ابزارهای خارجی ناشناس.",
            "• Clean Architecture: Built on official Microsoft .NET 10 with no unknown third-party trackers or bloatware.");
        if (PrivacyBullet5Text != null) PrivacyBullet5Text.Text = T(
            "• تونل هوشمند و اپراتورها: تشخیص اختیاری اپراتور (ASN/DNS)، ثبت خودکار کلید رایگان Cloudflare WARP و دریافت فیدهای عمومی MTProto/VLESS قابل خاموش‌کردن در تب کانفیگ‌ها است.",
            "• Smart Hybrid Tunnel & ISP: Optional ASN/DNS ISP detection, free Cloudflare WARP key registration, and toggleable public MTProto/VLESS fallback feeds in the Configs tab.");
        if (PrivacyCloseBtn != null) PrivacyCloseBtn.Content = T("متوجه شدم", "Got it");

        if (UpdateModalCard != null) UpdateModalCard.FlowDirection = dir;
        if (UpdateBadgeText != null) UpdateBadgeText.Text = T("به‌روزرسانی", "Update");
        if (UpdateNowBtn != null && !_updateDownloading) UpdateNowBtn.Content = T("نصب آپدیت", "Install Update");
        if (UpdateLaterBtn != null && !_updateDownloading) UpdateLaterBtn.Content = T("بعداً", "Later");

        if (GameScanStatusBorder != null) GameScanStatusBorder.FlowDirection = dir;
        if (SocialScanStatusBorder != null) SocialScanStatusBorder.FlowDirection = dir;
        if (ConfigsHeaderBorder != null) ConfigsHeaderBorder.FlowDirection = dir;
        if (ConfigsInputBorder != null) ConfigsInputBorder.FlowDirection = dir;
        if (ConfigsStatusBorder != null) ConfigsStatusBorder.FlowDirection = dir;
        if (ConfigsActionsPanel != null) ConfigsActionsPanel.FlowDirection = dir;
        if (SmartTunnelBorder != null) SmartTunnelBorder.FlowDirection = dir;
        if (SmartTunnelActionsPanel != null) SmartTunnelActionsPanel.FlowDirection = dir;
        if (SmartTunnelTitleText != null) SmartTunnelTitleText.Text = T("تونل هوشمند و نامحدود تلگرام / AI (WARP + Fallback)", "Smart Unlimited Tunnel for Telegram / AI (WARP + Fallback)");
        if (SmartHybridTunnelCheckBox != null) SmartHybridTunnelCheckBox.Content = T("فعال‌سازی Smart Hybrid (تلگرام و AI از تونل نامحدود، بقیه مستقیم از ByeDPI)", "Enable Smart Hybrid (Telegram & AI via tunnel, others direct via ByeDPI)");
        if (AutoFailoverTunnelCheckBox != null) AutoFailoverTunnelCheckBox.Content = T("انتقال خودکار سرویس‌هایی که با DPI باز نمی‌شوند به تونل نامحدود", "Auto-failover DPI-blocked services to unlimited tunnel");
        if (PublicFallbackCheckBox != null) PublicFallbackCheckBox.Content = T("استفاده از فید پشتیبان عمومی (VLESS TCP-443 / MTProto) در صورت بسته بودن UDP", "Enable public TCP-443 / MTProto fallback when UDP is blocked");
        if (ScanWarpBtn != null) ScanWarpBtn.Content = T("اسکن IP تمیز WARP", "Scan Clean WARP IP");
        if (FetchMtprotoBtn != null) FetchMtprotoBtn.Content = T("پروکسی زنده تلگرام (MTProto)", "Live Telegram MTProto");
        if (TelegramSocksBtn != null) TelegramSocksBtn.Content = T("اتصال تلگرام دسکتاپ (1080)", "Telegram Desktop (1080)");
        if (IspPillPanel != null) IspPillPanel.FlowDirection = dir;
        if (IspPrefixText != null) IspPrefixText.Text = T("ISP:", "ISP:");
        UpdateIspBadgeUi();
        if (UseCustomProxyCheckBox != null) UseCustomProxyCheckBox.Content = T("استفاده از کانفیگ سفارشی (Xray / SOCKS5 / HTTP) به‌جای ByeDPI", "Use custom proxy config (Xray / SOCKS5 / HTTP) instead of ByeDPI");
        if (AutoSwitchProxyCheckBox != null) AutoSwitchProxyCheckBox.Content = T("اتوسوییچ خودکار: در صورت عدم اتصال، کانفیگ بعدی تست شود", "Auto-Switch: try next config automatically on failure");
        if (ConfigsPasteLabelText != null) ConfigsPasteLabelText.Text = T("لینک کانفیگ، متن کپی‌شده از تلگرام، JSON / YAML یا Base64:", "Proxy link, copied Telegram text, JSON / YAML or Base64:");
        if (AddConfigBtn != null) AddConfigBtn.Content = T("+ افزودن کانفیگ", "+ Add Config");
        if (ImportConfigFileBtn != null) ImportConfigFileBtn.Content = T("ایمپورت فایل...", "Import File...");
        if (PingAllConfigsBtn != null) PingAllConfigsBtn.Content = _isPingingAll ? T("توقف پینگ", "Stop Ping") : T("پینگ و سورت", "Ping & Sort");
        if (RemoveFailedConfigsBtn != null) RemoveFailedConfigsBtn.Content = T("حذف ناموفق‌ها", "Remove Failed");
        if (ClearConfigsBtn != null) ClearConfigsBtn.Content = T("پاک کردن همه", "Clear All");
        if (ConfigSearchBox != null) ConfigSearchBox.FlowDirection = dir;
        if (ConfigSearchWatermark != null)
        {
            ConfigSearchWatermark.Text = T("جستجوی کانفیگ...", "Search configs...");
            ConfigSearchWatermark.FlowDirection = dir;
            ConfigSearchWatermark.HorizontalAlignment = en ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            ConfigSearchWatermark.Margin = en ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0);
        }
        if (ConfigsEmptyText != null)
        {
            ConfigsEmptyText.FlowDirection = dir;
            ConfigsEmptyText.Text = T(
                "هنوز کانفیگی اضافه نشده. لینک، متن تلگرام، JSON / Clash / Base64 را اینجا پیست یا رها کنید.",
                "No configs yet. Paste or drop proxy links, Telegram messages, JSON, Clash YAML, or Base64.");
        }
        if (ConfigsStatusText != null && (_settings.ProxyConfigs?.Count ?? 0) == 0)
        {
            ConfigsStatusText.Text = T("تا ۵۰۰۰ کانفیگ اضافه کنید، پینگ بگیرید و بر اساس کمترین پینگ سورت کنید.", "Add up to 5,000 configs, ping them, and sort fastest first.");
        }

        ApplyShellDirection();
        RefreshTrayMenuLabels();

        if (!_isConnected && Volatile.Read(ref _isProcessing) == 0)
        {
            if (StatusHeadlineText != null) StatusHeadlineText.Text = T("آماده اتصال", "Ready to connect");
            if (StatusSubLabel != null) StatusSubLabel.Text = T("ترافیک بدون فیلترشکن است", "Traffic is direct (no VPN)");
            ApplyStatusIndicators(T("آماده اتصال", "Ready"), "StatusWarnBrush");
            UpdateIdleStrategyBadgeForConfigs();
            UpdateTrayState(T("Beshkan - آماده اتصال", "Beshkan - Ready"), T("اتصال", "Connect"));
        }
        else if (_isConnected)
        {
            bool hasWarning = !string.IsNullOrWhiteSpace(_connectedWarningDetail);
            if (StatusHeadlineText != null) StatusHeadlineText.Text = hasWarning ? T("متصل با هشدار", "Connected (warning)") : T("متصل", "Connected");
            ApplyStatusIndicators(hasWarning ? T("متصل با هشدار", "Warning") : T("متصل", "Connected"), hasWarning ? "StatusWarnBrush" : "StatusOkBrush");
            ApplyStrategyBadge(T("استراتژی:", "Strategy:"), _activeStrategyName);
            if (!hasWarning && _lastLatencyMs > 0 && StatusSubLabel != null)
            {
                StatusSubLabel.Text = T($"ترافیک فعال \u2022 {_lastLatencyMs} میلی‌ثانیه", $"Bypass active \u2022 {_lastLatencyMs} ms");
            }
        }

        if (refreshLists)
        {
            PopulateThemePresets();
            UpdatePresetSelectionHighlight();
            SyncSelectedGames(persist: false);
            SyncSelectedSocialApps(persist: false);
            RefreshGamesList(GameSearchBox?.Text ?? string.Empty);
            RefreshSocialList(SocialSearchBox?.Text ?? string.Empty);
            RefreshConfigsList();
            PopulateQuickSelect();
        }
    }

    private void UpdateMobileViewTitle(int index)
    {
        if (MobileViewTitleText == null)
        {
            return;
        }

        MobileViewTitleText.Text = index switch
        {
            1 => T("اسکن گیم", "Game Scan"),
            2 => T("شبکه اجتماعی", "Social & API"),
            3 => T("کانفیگ‌ها", "Configs"),
            4 => T("تنظیمات", "Settings"),
            _ => T("اتصال", "Connect")
        };
    }
}
