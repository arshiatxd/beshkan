namespace Beshkan;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Beshkan.Models;
using Beshkan.Services;
using Microsoft.Win32;

public partial class MainWindow
{
    private bool _suppressConfigEvents;
    private string _detectedIspShort = "Auto";
    private readonly Dictionary<string, (bool Ok, string Message)> _configTestResults = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _configTestingIds = new(StringComparer.OrdinalIgnoreCase);

    private void SyncConfigsControls()
    {
        if (UseCustomProxyCheckBox == null || AutoSwitchProxyCheckBox == null)
        {
            return;
        }

        _suppressConfigEvents = true;
        try
        {
            _settings.ProxyConfigs ??= new List<ProxyConfigEntry>();
            UseCustomProxyCheckBox.IsChecked = _settings.CustomProxyEnabled;
            AutoSwitchProxyCheckBox.IsChecked = _settings.ProxyAutoSwitch;
            AutoSwitchProxyCheckBox.IsEnabled = _settings.CustomProxyEnabled && !_isConnected && Volatile.Read(ref _isProcessing) == 0;
            if (SmartHybridTunnelCheckBox != null) SmartHybridTunnelCheckBox.IsChecked = _settings.SmartHybridTunnelEnabled;
            if (AutoFailoverTunnelCheckBox != null) AutoFailoverTunnelCheckBox.IsChecked = _settings.AutoFailoverToTunnel;
            if (PublicFallbackCheckBox != null) PublicFallbackCheckBox.IsChecked = _settings.PublicFallbackEnabled;
        }
        finally
        {
            _suppressConfigEvents = false;
        }

        UpdateIspBadgeUi();
        RefreshConfigsList();
        UpdateIdleStrategyBadgeForConfigs();
    }

    private void UpdateIspBadgeUi(IspProfile? detected = null)
    {
        if (IspBadgeText == null) return;
        if (detected != null)
        {
            _detectedIspShort = detected.ShortName;
        }
        if (string.Equals(_settings.SelectedIspId, "auto", StringComparison.OrdinalIgnoreCase))
        {
            IspBadgeText.Text = string.Equals(_detectedIspShort, "Auto", StringComparison.OrdinalIgnoreCase)
                ? T("خودکار", "Auto")
                : $"{T("خودکار", "Auto")} ({_detectedIspShort})";
        }
        else
        {
            var prof = IspProfileService.GetProfile(_settings.SelectedIspId);
            IspBadgeText.Text = prof.ShortName;
        }
    }

    private void SmartHybridCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressConfigEvents || !IsLoaded) return;
        _settings.SmartHybridTunnelEnabled = SmartHybridTunnelCheckBox.IsChecked == true;
        SettingsStore.SaveSettings(_settings);
    }

    private void AutoFailoverTunnelCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressConfigEvents || !IsLoaded) return;
        _settings.AutoFailoverToTunnel = AutoFailoverTunnelCheckBox.IsChecked == true;
        _socksRelay.AutoFailoverToSecondary = _settings.AutoFailoverToTunnel;
        SettingsStore.SaveSettings(_settings);
    }

    private void PublicFallbackCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressConfigEvents || !IsLoaded) return;
        _settings.PublicFallbackEnabled = PublicFallbackCheckBox.IsChecked == true;
        SettingsStore.SaveSettings(_settings);
    }

    private async void ScanWarpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ScanWarpBtn == null || SmartTunnelStatusText == null) return;
        ScanWarpBtn.IsEnabled = false;
        SmartTunnelStatusText.Visibility = Visibility.Visible;
        SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextBrush");
        SmartTunnelStatusText.Text = T("در حال اسکن IPهای تمیز کلودفلر برای اپراتور شما...", "Scanning clean Cloudflare WARP endpoints for your ISP...");

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var profile = string.Equals(_settings.SelectedIspId, "auto", StringComparison.OrdinalIgnoreCase)
                ? await IspProfileService.DetectIspAsync(cts.Token)
                : IspProfileService.GetProfile(_settings.SelectedIspId);
            UpdateIspBadgeUi(profile);

            var winners = await SmartTunnelService.ScanCleanWarpEndpointsAsync(profile, 3, cts.Token);
            if (winners.Count > 0)
            {
                _settings.WarpEndpointsByIsp[profile.Id] = winners[0].Endpoint;
                SettingsStore.SaveSettings(_settings);
                string summary = string.Join(" \u2022 ", winners.Select(w => $"{w.Endpoint} ({w.RttMs}ms)"));
                SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusOkBrush");
                SmartTunnelStatusText.Text = T($"سریع‌ترین IP ({profile.ShortName}): {summary}", $"Best WARP IPs ({profile.ShortName}): {summary}");
            }
            else
            {
                SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusWarnBrush");
                SmartTunnelStatusText.Text = T("پاسخ مستقیمی از WARP دریافت نشد؛ فید TCP-443 پشتیبان در اتصال استفاده می‌شود.", "No direct WARP endpoint responded; TCP-443 fallback will be used on connect.");
            }
        }
        catch (Exception ex)
        {
            SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusFailBrush");
            SmartTunnelStatusText.Text = ex.Message;
        }
        finally
        {
            ScanWarpBtn.IsEnabled = true;
        }
    }

    private async void FetchMtprotoBtn_Click(object sender, RoutedEventArgs e)
    {
        if (FetchMtprotoBtn == null || SmartTunnelStatusText == null || MtprotoResultsPanel == null) return;
        FetchMtprotoBtn.IsEnabled = false;
        SmartTunnelStatusText.Visibility = Visibility.Visible;
        SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextBrush");
        SmartTunnelStatusText.Text = T("در حال دریافت و تست پینگ پروکسی‌های زنده MTProto تلگرام...", "Fetching and pinging live Telegram MTProto proxies...");
        MtprotoResultsPanel.Children.Clear();
        MtprotoResultsPanel.Visibility = Visibility.Collapsed;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(22));
            var profile = string.Equals(_settings.SelectedIspId, "auto", StringComparison.OrdinalIgnoreCase)
                ? IspProfileService.GetProfile("auto")
                : IspProfileService.GetProfile(_settings.SelectedIspId);
            int? bootstrap = _isConnected ? _socksRelay.ListenPort : null;
            var best = await SmartTunnelService.FetchBestMtprotoProxiesAsync(profile, bootstrap, 3, cts.Token);
            if (best.Count == 0)
            {
                SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusWarnBrush");
                SmartTunnelStatusText.Text = T("پروکسی MTProto فعالی روی این اینترنت پیدا نشد. ابتدا بشکن را وصل کنید و دوباره بزنید.", "No live MTProto proxy reachable right now. Connect Beshkan first and retry.");
                return;
            }

            SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusOkBrush");
            SmartTunnelStatusText.Text = T($"{best.Count} پروکسی زنده FakeTLS پیدا شد:", $"Found {best.Count} live FakeTLS proxies:");
            MtprotoResultsPanel.Visibility = Visibility.Visible;

            foreach (var item in best)
            {
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3), FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lbl = new TextBlock
                {
                    Text = $"{item.Server}:{item.Port} ({item.LatencyMs} ms){(item.IsFakeTls ? " • FakeTLS" : string.Empty)}",
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    FlowDirection = FlowDirection.LeftToRight,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                lbl.SetResourceReference(TextBlock.FontFamilyProperty, "NumericFont");
                lbl.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
                Grid.SetColumn(lbl, 0);
                row.Children.Add(lbl);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                string tgLink = item.TgUri;
                var openBtn = new Button { Content = T("اتصال", "Open"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(4, 0, 4, 0) };
                openBtn.SetResourceReference(StyleProperty, "XpActionButtonStyle");
                openBtn.Click += (_, _) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tgLink) { UseShellExecute = true }); }
                    catch { Clipboard.SetText(tgLink); }
                };
                var copyBtn = new Button { Content = T("کپی", "Copy"), Padding = new Thickness(8, 2, 8, 2) };
                copyBtn.SetResourceReference(StyleProperty, "XpActionButtonStyle");
                copyBtn.Click += (_, _) =>
                {
                    Clipboard.SetText(tgLink);
                    SmartTunnelStatusText.Text = T("لینک MTProto در کلیپ‌بورد کپی شد.", "MTProto link copied.");
                };
                btns.Children.Add(openBtn);
                btns.Children.Add(copyBtn);
                Grid.SetColumn(btns, 1);
                row.Children.Add(btns);
                MtprotoResultsPanel.Children.Add(row);
            }
        }
        catch (Exception ex)
        {
            SmartTunnelStatusText.SetResourceReference(TextBlock.ForegroundProperty, "StatusFailBrush");
            SmartTunnelStatusText.Text = ex.Message;
        }
        finally
        {
            FetchMtprotoBtn.IsEnabled = true;
        }
    }

    private void IspPillBtn_Click(object sender, RoutedEventArgs e)
    {
        if (IspSelectModal == null || IspModalListPanel == null) return;
        IspModalListPanel.Children.Clear();
        bool en = IsEnglish;
        FlowDirection dir = en ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        IspSelectModalCard.FlowDirection = dir;
        IspModalTitleText.Text = T("انتخاب اپراتور اینترنت (ISP)", "Select Internet Provider (ISP)");
        IspModalCloseBtn.Content = T("بستن", "Close");

        foreach (var prof in IspProfileService.Profiles)
        {
            bool selected = string.Equals(_settings.SelectedIspId, prof.Id, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Content = en ? prof.NameEn : prof.NameFa,
                HorizontalContentAlignment = en ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 0, 0, 5),
                FontWeight = selected ? FontWeights.Bold : FontWeights.Normal
            };
            btn.SetResourceReference(StyleProperty, "XpActionButtonStyle");
            if (selected)
            {
                btn.SetResourceReference(BorderBrushProperty, "AccentBrush");
                btn.BorderThickness = new Thickness(2);
            }
            string id = prof.Id;
            btn.Click += (_, _) =>
            {
                _settings.SelectedIspId = id;
                IspProfileService.InvalidateCache();
                SettingsStore.SaveSettings(_settings);
                UpdateIspBadgeUi();
                IspSelectModal.Visibility = Visibility.Collapsed;
            };
            IspModalListPanel.Children.Add(btn);
        }

        IspSelectModal.Visibility = Visibility.Visible;
    }

    private void CloseIspModal_Click(object sender, RoutedEventArgs e)
    {
        if (IspSelectModal != null)
        {
            IspSelectModal.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateIdleStrategyBadgeForConfigs()
    {
        if (_isConnected || Volatile.Read(ref _isProcessing) != 0)
        {
            return;
        }

        if (_settings.CustomProxyEnabled)
        {
            var active = GetActiveProxyConfig();
            if (active != null)
            {
                ApplyStrategyBadge(T("کانفیگ:", "Config:"), active.Name);
                return;
            }
            ApplyStrategyBadge(T("کانفیگ:", "Config:"), T("انتخاب نشده", "None"));
            return;
        }

        ApplyStrategyBadge(T("پیشنهادی:", "Suggested:"), BypassCatalog.IranStrategies[0].Name);
    }

    private ProxyConfigEntry? GetActiveProxyConfig()
    {
        var list = _settings.ProxyConfigs;
        if (list == null || list.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(_settings.ActiveProxyId))
        {
            var found = list.FirstOrDefault(p => string.Equals(p.Id, _settings.ActiveProxyId, StringComparison.OrdinalIgnoreCase));
            if (found != null)
            {
                return found;
            }
        }

        return list[0];
    }

    private List<ProxyConfigEntry> BuildOrderedProxyCandidates()
    {
        var all = (_settings.ProxyConfigs ?? new List<ProxyConfigEntry>())
            .Where(p => !string.IsNullOrWhiteSpace(p.UriOrJson))
            .ToList();
        if (all.Count == 0)
        {
            return new List<ProxyConfigEntry>();
        }

        var active = GetActiveProxyConfig();
        if (!_settings.ProxyAutoSwitch)
        {
            return active != null ? new List<ProxyConfigEntry> { active } : new List<ProxyConfigEntry>();
        }

        var ordered = new List<ProxyConfigEntry>(all.Count);
        if (active != null)
        {
            ordered.Add(active);
        }
        foreach (var item in all)
        {
            if (active == null || !string.Equals(item.Id, active.Id, StringComparison.OrdinalIgnoreCase))
            {
                ordered.Add(item);
            }
        }
        return ordered;
    }

    private void SetConfigsControlsEnabled(bool enabled)
    {
        if (UseCustomProxyCheckBox != null) UseCustomProxyCheckBox.IsEnabled = enabled;
        if (AutoSwitchProxyCheckBox != null) AutoSwitchProxyCheckBox.IsEnabled = enabled && _settings.CustomProxyEnabled;
        if (SmartHybridTunnelCheckBox != null) SmartHybridTunnelCheckBox.IsEnabled = enabled;
        if (AutoFailoverTunnelCheckBox != null) AutoFailoverTunnelCheckBox.IsEnabled = enabled;
        if (PublicFallbackCheckBox != null) PublicFallbackCheckBox.IsEnabled = enabled;
        if (IspPillBtn != null) IspPillBtn.IsEnabled = enabled;
        if (ClearConfigsBtn != null) ClearConfigsBtn.IsEnabled = enabled && (_settings.ProxyConfigs?.Count ?? 0) > 0;
        RefreshConfigsList();
    }

    private void UseCustomProxyCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressConfigEvents || !IsLoaded)
        {
            return;
        }

        _settings.CustomProxyEnabled = UseCustomProxyCheckBox.IsChecked == true;
        SettingsStore.SaveSettings(_settings);
        if (AutoSwitchProxyCheckBox != null)
        {
            AutoSwitchProxyCheckBox.IsEnabled = _settings.CustomProxyEnabled && !_isConnected && Volatile.Read(ref _isProcessing) == 0;
        }
        UpdateIdleStrategyBadgeForConfigs();
        SetConfigsStatus(
            _settings.CustomProxyEnabled
                ? T("حالت کانفیگ سفارشی فعال شد. اتصال فقط از طریق کانفیگ‌ها انجام می‌شود.", "Custom config mode enabled. Connect uses your configs only.")
                : T("حالت پیش‌فرض بای‌پس DPI فعال است.", "Default ByeDPI bypass mode active."),
            "StatusOkBrush");
    }

    private void AutoSwitchProxyCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressConfigEvents || !IsLoaded)
        {
            return;
        }

        _settings.ProxyAutoSwitch = AutoSwitchProxyCheckBox.IsChecked == true;
        SettingsStore.SaveSettings(_settings);
        SetConfigsStatus(
            _settings.ProxyAutoSwitch
                ? T("اتوسوییچ روشن شد: در صورت عدم اتصال، کانفیگ‌ها به ترتیب تست می‌شوند.", "Auto-Switch enabled: failed configs roll over automatically.")
                : T("اتوسوییچ خاموش شد: فقط کانفیگ فعال تست می‌شود.", "Auto-Switch disabled: only the active config is tried."),
            "SecondaryTextBrush");
    }

    private void AddConfigBtn_Click(object sender, RoutedEventArgs e)
    {
        string raw = ConfigPasteBox?.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            SetConfigsStatus(T("ابتدا لینک یا متن کانفیگ را در کادر وارد کنید.", "Paste a config link, Base64, JSON, or YAML first."), "StatusWarnBrush");
            return;
        }

        if (AddConfigsFromText(raw, "Pasted"))
        {
            ConfigPasteBox!.Text = string.Empty;
        }
    }

    private bool AddConfigsFromText(string raw, string sourceName)
    {
        if (!ProxyFileImporter.TryImportText(raw, sourceName, out var imported, out string err) || imported == null || imported.Entries.Count == 0)
        {
            SetConfigsStatus(string.IsNullOrWhiteSpace(err) ? T("کانفیگ معتبری یافت نشد.", "No valid config found.") : err, "StatusFailBrush");
            return false;
        }

        int added = MergeImportedConfigs(imported.Entries);
        if (added > 0)
        {
            SetConfigsStatus(
                T($"{added} کانفیگ با موفقیت اضافه شد.", $"Added {added} config(s)."),
                "StatusOkBrush");
        }
        else
        {
            SetConfigsStatus(
                T("این کانفیگ(ها) قبلاً اضافه شده‌اند.", "All provided config(s) already exist."),
                "StatusWarnBrush");
        }
        return added > 0;
    }

    private void ImportConfigFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Proxy Configs (*.json;*.txt;*.yaml;*.yml;*.sub;*.conf)|*.json;*.txt;*.yaml;*.yml;*.sub;*.conf|All Files (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }

        int totalAdded = 0;
        string lastError = string.Empty;
        foreach (string file in dlg.FileNames)
        {
            if (ProxyFileImporter.TryImportFile(file, out var imported, out string err) && imported != null)
            {
                totalAdded += MergeImportedConfigs(imported.Entries);
            }
            else if (!string.IsNullOrWhiteSpace(err))
            {
                lastError = err;
            }
        }

        if (totalAdded > 0)
        {
            SetConfigsStatus(
                T($"{totalAdded} کانفیگ از فایل وارد شد.", $"Imported {totalAdded} config(s) from file."),
                "StatusOkBrush");
        }
        else
        {
            SetConfigsStatus(
                string.IsNullOrWhiteSpace(lastError)
                    ? T("کانفیگ جدیدی در فایل یافت نشد.", "No new configs found in file.")
                    : lastError,
                "StatusFailBrush");
        }
    }

    private int MergeImportedConfigs(IReadOnlyList<ImportedProxyEntry> entries)
    {
        _settings.ProxyConfigs ??= new List<ProxyConfigEntry>();
        var existing = new HashSet<string>(
            _settings.ProxyConfigs.Select(p => (p.UriOrJson ?? string.Empty).Trim()),
            StringComparer.Ordinal);

        int added = 0;
        foreach (var entry in entries)
        {
            string payload = (entry.UriOrJson ?? string.Empty).Trim();
            if (payload.Length == 0 || !existing.Add(payload))
            {
                continue;
            }

            string id = $"px-{Guid.NewGuid().ToString("N")[..8]}";
            _settings.ProxyConfigs.Add(new ProxyConfigEntry
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(entry.Label) ? $"Config {_settings.ProxyConfigs.Count + 1}" : entry.Label.Trim(),
                ProtocolLabel = string.IsNullOrWhiteSpace(entry.ProtocolLabel) ? "PROXY" : entry.ProtocolLabel.Trim(),
                UriOrJson = payload
            });
            added++;
        }

        if (added > 0)
        {
            if (string.IsNullOrWhiteSpace(_settings.ActiveProxyId) || !_settings.ProxyConfigs.Any(p => string.Equals(p.Id, _settings.ActiveProxyId, StringComparison.OrdinalIgnoreCase)))
            {
                _settings.ActiveProxyId = _settings.ProxyConfigs[0].Id;
            }
            SettingsStore.SaveSettings(_settings);
            RefreshConfigsList();
            UpdateIdleStrategyBadgeForConfigs();
        }
        return added;
    }

    private void ClearConfigsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isConnected || Volatile.Read(ref _isProcessing) != 0)
        {
            return;
        }

        _settings.ProxyConfigs.Clear();
        _settings.ActiveProxyId = string.Empty;
        _settings.CustomProxyEnabled = false;
        _configTestResults.Clear();
        _configTestingIds.Clear();
        SettingsStore.SaveSettings(_settings);
        SyncConfigsControls();
        SetConfigsStatus(T("همه کانفیگ‌ها حذف شدند.", "All configs cleared."), "SecondaryTextBrush");
    }

    private void ConfigsDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void ConfigsDropZone_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            int added = 0;
            string lastErr = string.Empty;
            foreach (string f in files)
            {
                if (ProxyFileImporter.TryImportFile(f, out var imported, out string err) && imported != null)
                {
                    added += MergeImportedConfigs(imported.Entries);
                }
                else
                {
                    lastErr = err;
                }
            }
            SetConfigsStatus(
                added > 0 ? T($"{added} کانفیگ اضافه شد.", $"Imported {added} config(s).") : (string.IsNullOrWhiteSpace(lastErr) ? T("کانفیگ جدیدی یافت نشد.", "No new configs found.") : lastErr),
                added > 0 ? "StatusOkBrush" : "StatusFailBrush");
            e.Handled = true;
        }
        else if (e.Data.GetDataPresent(DataFormats.UnicodeText) && e.Data.GetData(DataFormats.UnicodeText) is string txt)
        {
            AddConfigsFromText(txt, "Dropped");
            e.Handled = true;
        }
    }

    private void SetConfigsStatus(string message, string brushKey)
    {
        if (ConfigsStatusText == null)
        {
            return;
        }
        ConfigsStatusText.Text = message;
        ConfigsStatusText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
    }

    private void RefreshConfigsList()
    {
        if (ConfigsListPanel == null)
        {
            return;
        }

        var configs = _settings.ProxyConfigs ?? new List<ProxyConfigEntry>();
        if (ClearConfigsBtn != null)
        {
            ClearConfigsBtn.IsEnabled = configs.Count > 0 && !_isConnected && Volatile.Read(ref _isProcessing) == 0;
        }

        ConfigsListPanel.Children.Clear();
        bool en = IsEnglish;
        FlowDirection dir = en ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        bool canEdit = !_isConnected && Volatile.Read(ref _isProcessing) == 0;

        if (configs.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = T(
                    "هنوز کانفیگی اضافه نشده است. لینک‌های vless:// ، vmess:// ، trojan:// ، ss:// ، socks5:// ، http:// یا فایل JSON / Clash / Base64 را اینجا وارد یا بکشید.",
                    "No configs yet. Paste or drop vless://, vmess://, trojan://, ss://, socks5://, http:// links, or JSON / Clash / Base64 files."),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 10, 4, 4),
                FontSize = 13,
                FlowDirection = dir
            };
            empty.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");
            empty.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextBrush");
            ConfigsListPanel.Children.Add(empty);
            return;
        }

        foreach (var entry in configs)
        {
            bool isActive = string.Equals(entry.Id, _settings.ActiveProxyId, StringComparison.OrdinalIgnoreCase);
            bool isTesting = _configTestingIds.Contains(entry.Id);

            var card = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(isActive ? 2 : 1),
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(12, 8, 12, 8),
                FlowDirection = dir
            };
            card.SetResourceReference(Border.BackgroundProperty, "ControlSurfaceBrush");
            card.SetResourceReference(Border.BorderBrushProperty, isActive ? "AccentBrush" : "ControlBorderBrush");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var headerRow = new WrapPanel { Orientation = Orientation.Horizontal };

            var nameText = new TextBlock
            {
                Text = entry.Name,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            nameText.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");
            nameText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
            headerRow.Children.Add(nameText);

            var protoBadge = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(2, 2, 4, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            protoBadge.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var protoLabel = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.ProtocolLabel) ? "PROXY" : entry.ProtocolLabel.ToUpperInvariant(),
                FontSize = 10,
                Foreground = Brushes.White,
                FlowDirection = FlowDirection.LeftToRight
            };
            protoLabel.SetResourceReference(TextBlock.FontFamilyProperty, "NumericFont");
            protoBadge.Child = protoLabel;
            headerRow.Children.Add(protoBadge);

            if (isActive)
            {
                var activeBadge = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(7, 1, 7, 1),
                    Margin = new Thickness(2, 2, 0, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                activeBadge.SetResourceReference(Border.BackgroundProperty, "StatusOkBrush");
                var activeLabel = new TextBlock
                {
                    Text = T("فعال", "Active"),
                    FontSize = 10,
                    Foreground = Brushes.White
                };
                activeLabel.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");
                activeBadge.Child = activeLabel;
                headerRow.Children.Add(activeBadge);
            }

            info.Children.Add(headerRow);

            if (_configTestResults.TryGetValue(entry.Id, out var testRes))
            {
                var resultText = new TextBlock
                {
                    Text = testRes.Ok ? T($"تست موفق \u2022 {testRes.Message}", $"OK \u2022 {testRes.Message}") : T($"ناموفق: {testRes.Message}", $"Failed: {testRes.Message}"),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                };
                resultText.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");
                resultText.SetResourceReference(TextBlock.ForegroundProperty, testRes.Ok ? "StatusOkBrush" : "StatusFailBrush");
                info.Children.Add(resultText);
            }

            Grid.SetColumn(info, 0);
            grid.Children.Add(info);

            var actions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };

            string entryId = entry.Id;
            if (!isActive)
            {
                var selectBtn = new Button
                {
                    Content = T("انتخاب", "Select"),
                    Padding = new Thickness(9, 3, 9, 3),
                    Margin = new Thickness(0, 2, 5, 2),
                    IsEnabled = canEdit
                };
                selectBtn.SetResourceReference(StyleProperty, "XpActionButtonStyle");
                selectBtn.Click += (_, _) =>
                {
                    _settings.ActiveProxyId = entryId;
                    SettingsStore.SaveSettings(_settings);
                    RefreshConfigsList();
                    UpdateIdleStrategyBadgeForConfigs();
                };
                actions.Children.Add(selectBtn);
            }

            var testBtn = new Button
            {
                Content = isTesting ? T("...", "...") : T("تست", "Test"),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 2, 5, 2),
                IsEnabled = !isTesting
            };
            testBtn.SetResourceReference(StyleProperty, "XpActionButtonStyle");
            testBtn.Click += async (_, _) => await TestSingleConfigAsync(entry);
            actions.Children.Add(testBtn);

            var delBtn = new Button
            {
                Content = T("حذف", "Delete"),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 2, 0, 2),
                IsEnabled = canEdit
            };
            delBtn.SetResourceReference(StyleProperty, "XpActionButtonStyle");
            delBtn.Click += (_, _) =>
            {
                _settings.ProxyConfigs?.RemoveAll(p => string.Equals(p.Id, entryId, StringComparison.OrdinalIgnoreCase));
                _configTestResults.Remove(entryId);
                if (string.Equals(_settings.ActiveProxyId, entryId, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.ActiveProxyId = _settings.ProxyConfigs?.FirstOrDefault()?.Id ?? string.Empty;
                }
                if ((_settings.ProxyConfigs?.Count ?? 0) == 0)
                {
                    _settings.CustomProxyEnabled = false;
                }
                SettingsStore.SaveSettings(_settings);
                SyncConfigsControls();
            };
            actions.Children.Add(delBtn);

            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);

            card.Child = grid;
            ConfigsListPanel.Children.Add(card);
        }
    }

    private async Task TestSingleConfigAsync(ProxyConfigEntry entry)
    {
        if (!_configTestingIds.Add(entry.Id))
        {
            return;
        }
        RefreshConfigsList();

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var (ok, msg) = await CustomProxyService.TestAsync(_coreDir, entry.UriOrJson, cts.Token);
            _configTestResults[entry.Id] = (ok, msg);
            SetConfigsStatus(
                ok
                    ? T($"«{entry.Name}» سالم است ({msg}).", $"'{entry.Name}' connected ({msg}).")
                    : T($"«{entry.Name}» ناموفق بود: {msg}", $"'{entry.Name}' failed: {msg}"),
                ok ? "StatusOkBrush" : "StatusFailBrush");
        }
        catch (Exception ex)
        {
            _configTestResults[entry.Id] = (false, ex.Message);
        }
        finally
        {
            _configTestingIds.Remove(entry.Id);
            RefreshConfigsList();
        }
    }
}
