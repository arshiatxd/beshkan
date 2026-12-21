namespace Beshkan;

using System;
using System.Windows;
using System.Windows.Media;
using Beshkan.Services;

public partial class MainWindow
{
    private bool _suppressLocaleEvents;

    private bool IsEnglish => string.Equals(_settings.Language, "en", StringComparison.OrdinalIgnoreCase);

    private string T(string fa, string en) => IsEnglish ? en : fa;

    private void ApplyFontScale()
    {
        double scale = double.IsNaN(_settings.FontScale) || double.IsInfinity(_settings.FontScale) || _settings.FontScale <= 0
            ? 1.0
            : Math.Clamp(_settings.FontScale, 0.85, 1.25);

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

            if (FontSmallRadio != null && FontNormalRadio != null && FontLargeRadio != null && FontXLargeRadio != null)
            {
                double s = _settings.FontScale;
                if (s < 0.95) FontSmallRadio.IsChecked = true;
                else if (s < 1.06) FontNormalRadio.IsChecked = true;
                else if (s < 1.16) FontLargeRadio.IsChecked = true;
                else FontXLargeRadio.IsChecked = true;
            }

            if (FontScaleValueText != null)
            {
                FontScaleValueText.Text = $"{Math.Round(_settings.FontScale * 100)}%";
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

        _settings.FontScale = next;
        SettingsStore.SaveSettings(_settings);
        ApplyFontScale();
        UpdateResponsiveLayout();
    }

    private void ApplyLanguage(bool refreshLists = true)
    {
        bool en = IsEnglish;
        FlowDirection dir = en ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;

        Title = en ? "Beshkan" : "بشکن | Beshkan";
        if (TitleBarText != null)
        {
            TitleBarText.Text = en ? "Beshkan" : "بشکن | Beshkan";
        }

        if (NavConnectText != null) NavConnectText.Text = T("اتصال", "Connect");
        if (NavScanText != null) NavScanText.Text = T("اسکن گیم", "Game Scan");
        if (NavSocialText != null) NavSocialText.Text = T("شبکه اجتماعی", "Social & API");
        if (NavSettingsText != null) NavSettingsText.Text = T("تنظیمات", "Settings");

        if (DrawerConnectText != null) DrawerConnectText.Text = T("اتصال", "Connect");
        if (DrawerScanText != null) DrawerScanText.Text = T("اسکن گیم", "Game Scan");
        if (DrawerSocialText != null) DrawerSocialText.Text = T("شبکه اجتماعی", "Social & API");
        if (DrawerSettingsText != null) DrawerSettingsText.Text = T("تنظیمات", "Settings");
        if (DrawerTitleText != null) DrawerTitleText.Text = T("منوی بشکن", "Beshkan Menu");

        if (MobileHeaderGrid != null) MobileHeaderGrid.FlowDirection = dir;
        if (StatusPillsPanel != null) StatusPillsPanel.FlowDirection = dir;
        if (PingPillPanel != null) PingPillPanel.FlowDirection = dir;
        if (StrategyPillPanel != null) StrategyPillPanel.FlowDirection = dir;
        if (DiscordLabelText != null) DiscordLabelText.Text = T("دیسکورد", "Discord");
        if (PingLabelText != null)
        {
            PingLabelText.Text = T("پینگ:", "Ping:");
            PingLabelText.Margin = en ? new Thickness(0, 0, 6, 0) : new Thickness(0, 0, 6, 0);
        }

        if (StatusHeadlineText != null) StatusHeadlineText.FlowDirection = dir;
        if (StatusSubLabel != null) StatusSubLabel.FlowDirection = dir;
        if (SidebarStatusLabel != null) SidebarStatusLabel.FlowDirection = dir;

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
        if (TelegramProxyBtn != null) TelegramProxyBtn.Content = T("پروکسی تلگرام (1080)", "Telegram Proxy (1080)");

        if (SettingsStackPanel != null) SettingsStackPanel.FlowDirection = dir;
        if (ThemeGroupBox != null) ThemeGroupBox.Header = T("حالت پوسته و تم‌های آماده", "Theme & Presets");
        if (ThemeLightRadio != null) ThemeLightRadio.Content = T("لایت مود (XP Luna)", "Light (XP Luna)");
        if (ThemeDarkRadio != null) ThemeDarkRadio.Content = T("دارک مود (XP Royale)", "Dark (XP Royale)");
        if (ThemeCustomRadio != null) ThemeCustomRadio.Content = T("شخصی‌سازی‌شده", "Custom");
        if (ResetThemeBtn != null) ResetThemeBtn.Content = T("بازگشت به پیش‌فرض", "Reset Default");
        if (SuggestedThemesLabel != null) SuggestedThemesLabel.Text = T("تم‌های آماده پیشنهادی:", "Suggested themes:");

        if (ColorsGroupBox != null) ColorsGroupBox.Header = T("رنگ‌های پوسته و دست", "Palette & Hand Color");
        if (LangFontGroupBox != null) LangFontGroupBox.Header = T("زبان و اندازه فونت", "Language & Font Size");
        if (LanguageLabelText != null) LanguageLabelText.Text = T("زبان برنامه:", "Language:");
        if (FontSizeLabelText != null) FontSizeLabelText.Text = T("اندازه فونت:", "Font size:");
        if (FontSmallRadio != null) FontSmallRadio.Content = T("کوچک", "Small");
        if (FontNormalRadio != null) FontNormalRadio.Content = T("عادی", "Normal");
        if (FontLargeRadio != null) FontLargeRadio.Content = T("بزرگ", "Large");
        if (FontXLargeRadio != null) FontXLargeRadio.Content = T("خیلی بزرگ", "XL");

        if (BehaviorGroupBox != null) BehaviorGroupBox.Header = T("تنظیمات اجرایی", "Behavior");
        if (MinimizeToTrayCheckBox != null) MinimizeToTrayCheckBox.Content = T("کوچک‌سازی در System Tray (جعبه ابزار اعلانات)", "Minimize to System Tray");
        if (SoundEnabledCheckBox != null) SoundEnabledCheckBox.Content = T("پخش صدای بشکن هنگام اتصال موفق", "Play snap sound on connect");
        if (PrivacyBtn != null) PrivacyBtn.Content = T("امنیت و حریم خصوصی", "Privacy & Security");
        if (CheckUpdateBtn != null) CheckUpdateBtn.Content = T("بررسی آپدیت", "Check Updates");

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
        if (ModalSaveBtn != null) ModalSaveBtn.Content = T("ذخیره", "Save");
        if (ModalCancelBtn != null) ModalCancelBtn.Content = T("انصراف", "Cancel");

        if (PrivacyModalCard != null) PrivacyModalCard.FlowDirection = dir;
        if (PrivacyTitleText != null) PrivacyTitleText.Text = T("امنیت و شفافیت فنی در بشکن", "Privacy & Technical Transparency");
        if (PrivacyCloseBtn != null) PrivacyCloseBtn.Content = T("متوجه شدم", "Got it");

        if (UpdateModalCard != null) UpdateModalCard.FlowDirection = dir;
        if (UpdateBadgeText != null) UpdateBadgeText.Text = T("به‌روزرسانی", "Update");
        if (UpdateNowBtn != null && !_updateDownloading) UpdateNowBtn.Content = T("نصب آپدیت", "Install Update");
        if (UpdateLaterBtn != null && !_updateDownloading) UpdateLaterBtn.Content = T("بعداً", "Later");

        if (GameScanStatusBorder != null) GameScanStatusBorder.FlowDirection = dir;
        if (SocialScanStatusBorder != null) SocialScanStatusBorder.FlowDirection = dir;

        if (!_isConnected)
        {
            if (StatusHeadlineText != null) StatusHeadlineText.Text = T("آماده اتصال", "Ready to connect");
            if (StatusSubLabel != null) StatusSubLabel.Text = T("ترافیک بدون فیلترشکن است", "Traffic is direct (no VPN)");
            if (SidebarStatusLabel != null) SidebarStatusLabel.Text = T("آماده اتصال", "Ready");
            if (StrategyPrefixText != null) StrategyPrefixText.Text = T("پیشنهادی:", "Suggested:");
        }
        else
        {
            if (StatusHeadlineText != null) StatusHeadlineText.Text = T("متصل", "Connected");
            if (SidebarStatusLabel != null) SidebarStatusLabel.Text = T("متصل", "Connected");
            if (StrategyPrefixText != null) StrategyPrefixText.Text = T("استراتژی:", "Strategy:");
        }

        if (refreshLists)
        {
            SyncSelectedGames(persist: false);
            SyncSelectedSocialApps(persist: false);
            RefreshGamesList(GameSearchBox?.Text ?? string.Empty);
            RefreshSocialList(SocialSearchBox?.Text ?? string.Empty);
            PopulateQuickSelect();
        }
    }
}
