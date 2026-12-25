namespace Beshkan;

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    private sealed class ConfigRowVm
    {
        public string Id { get; init; } = string.Empty;
        public ProxyConfigEntry Entry { get; init; } = null!;
        public string Name { get; init; } = string.Empty;
        public string ProtocolLabel { get; init; } = "PROXY";
        public FlowDirection CardFlowDirection { get; init; }
        public Brush CardBorderBrush { get; init; } = Brushes.Gray;
        public Thickness CardBorderThickness { get; init; } = new(1);
        public string PingText { get; init; } = string.Empty;
        public Brush PingBadgeBrush { get; init; } = Brushes.Gray;
        public Visibility PingBadgeVisibility { get; init; } = Visibility.Collapsed;
        public string ActiveBadgeText { get; init; } = string.Empty;
        public Visibility ActiveBadgeVisibility { get; init; } = Visibility.Collapsed;
        public string TestResultText { get; init; } = string.Empty;
        public Brush TestResultBrush { get; init; } = Brushes.Gray;
        public Visibility TestResultVisibility { get; init; } = Visibility.Collapsed;
        public string SelectBtnText { get; init; } = string.Empty;
        public Visibility SelectBtnVisibility { get; init; } = Visibility.Visible;
        public string TestBtnText { get; init; } = string.Empty;
        public string DeleteBtnText { get; init; } = string.Empty;
        public bool CanEdit { get; init; }
        public bool CanTest { get; init; }
    }

    private bool _suppressConfigEvents;
    private string _detectedIspShort = "Auto";
    private readonly Dictionary<string, (bool Ok, string Message)> _configTestResults = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _configTestingIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly ObservableCollection<ConfigRowVm> _configRows = new();
    private CancellationTokenSource? _pingAllCts;
    private bool _isPingingAll;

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

        if (ConfigsListBox != null && ConfigsListBox.ItemsSource == null)
        {
            ConfigsListBox.ItemsSource = _configRows;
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
        SmartTunnelStatusText.Text = T("در حال اسکن IPهای تمیز کلودفلر برای ISP شما...", "Scanning clean Cloudflare WARP endpoints for your ISP...");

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
                    Text = $"{item.Server}:{item.Port} ({item.LatencyMs} ms){(item.IsFakeTls ? " \u2022 FakeTLS" : string.Empty)}",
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

        (string Tag, string TitleFa, string TitleEn)[] categories =
        [
            ("auto", "خودکار", "Automatic"),
            ("home", "خانگی / فیبر / ADSL", "Home / Fiber / ADSL"),
            ("mobile", "سیم‌کارت (Mobile)", "Mobile Carriers"),
            ("tdlte", "TD-LTE", "TD-LTE")
        ];

        foreach (var (catTag, titleFa, titleEn) in categories)
        {
            var items = IspProfileService.Profiles.Where(p => string.Equals(p.CategoryTag, catTag, StringComparison.OrdinalIgnoreCase)).ToList();
            if (items.Count == 0) continue;

            var catHeader = new TextBlock
            {
                Text = en ? titleEn : titleFa,
                FontSize = 11.5,
                Margin = new Thickness(2, 6, 2, 3),
                FlowDirection = dir
            };
            catHeader.SetResourceReference(TextBlock.FontFamilyProperty, "LalezarFont");
            catHeader.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            IspModalListPanel.Children.Add(catHeader);

            foreach (var prof in items)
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
        if (ClearConfigsBtn != null) ClearConfigsBtn.IsEnabled = enabled && (_settings.ProxyConfigs?.Count ?? 0) > 0 && !_isPingingAll;
        if (RemoveFailedConfigsBtn != null) RemoveFailedConfigsBtn.IsEnabled = enabled && !_isPingingAll;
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

    private async void AddConfigBtn_Click(object sender, RoutedEventArgs e)
    {
        string raw = ConfigPasteBox?.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            SetConfigsStatus(T("ابتدا لینک یا متن کانفیگ را در کادر وارد کنید.", "Paste a config link, Base64, JSON, or YAML first."), "StatusWarnBrush");
            return;
        }

        if (AddConfigBtn != null) AddConfigBtn.IsEnabled = false;
        try
        {
            bool ok = await AddConfigsFromTextAsync(raw, "Pasted");
            if (ok && ConfigPasteBox != null)
            {
                ConfigPasteBox.Text = string.Empty;
            }
        }
        finally
        {
            if (AddConfigBtn != null) AddConfigBtn.IsEnabled = true;
        }
    }

    private async Task<bool> AddConfigsFromTextAsync(string raw, string sourceName)
    {
        var (ok, imported, err) = await Task.Run(() =>
        {
            bool parsedOk = ProxyFileImporter.TryImportText(raw, sourceName, out var res, out string error);
            return (parsedOk, res, error);
        });

        if (!ok || imported == null || imported.Entries.Count == 0)
        {
            SetConfigsStatus(string.IsNullOrWhiteSpace(err) ? T("کانفیگ معتبری یافت نشد.", "No valid config found.") : err, "StatusFailBrush");
            return false;
        }

        var (added, hitCap) = MergeImportedConfigs(imported.Entries);
        if (added > 0)
        {
            SetConfigsStatus(
                hitCap
                    ? T($"{added} کانفیگ اضافه شد (سقف ۵۰۰۰ کانفیگ پر شد).", $"Added {added} config(s) (5,000 limit reached).")
                    : T($"{added} کانفیگ با موفقیت اضافه شد.", $"Added {added} config(s)."),
                "StatusOkBrush");
        }
        else if (hitCap)
        {
            SetConfigsStatus(T("سقف ۵۰۰۰ کانفیگ پر شده است.", "5,000 config limit reached."), "StatusWarnBrush");
        }
        else
        {
            SetConfigsStatus(
                T("این کانفیگ(ها) قبلاً اضافه شده‌اند.", "All provided config(s) already exist."),
                "StatusWarnBrush");
        }
        return added > 0;
    }

    private async void ImportConfigFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Proxy Configs (*.json;*.vless;*.txt;*.yaml;*.yml;*.sub;*.conf)|*.json;*.vless;*.txt;*.yaml;*.yml;*.sub;*.conf|All Files (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog(this) != true)
        {
            return;
        }

        if (ImportConfigFileBtn != null) ImportConfigFileBtn.IsEnabled = false;
        try
        {
            var (allEntries, lastError) = await Task.Run(() =>
            {
                var list = new List<ImportedProxyEntry>();
                string errText = string.Empty;
                foreach (string file in dlg.FileNames)
                {
                    if (ProxyFileImporter.TryImportFile(file, out var imported, out string err) && imported != null)
                    {
                        list.AddRange(imported.Entries);
                    }
                    else if (!string.IsNullOrWhiteSpace(err))
                    {
                        errText = err;
                    }
                }
                return (list, errText);
            });

            var (totalAdded, hitCap) = MergeImportedConfigs(allEntries);
            if (totalAdded > 0)
            {
                SetConfigsStatus(
                    hitCap
                        ? T($"{totalAdded} کانفیگ از فایل ایمپورت شد (سقف ۵۰۰۰ پر شد).", $"Imported {totalAdded} config(s) (5,000 limit reached).")
                        : T($"{totalAdded} کانفیگ از فایل ایمپورت شد.", $"Imported {totalAdded} config(s) from file."),
                    "StatusOkBrush");
            }
            else
            {
                SetConfigsStatus(
                    hitCap
                        ? T("سقف ۵۰۰۰ کانفیگ پر شده است.", "5,000 config limit reached.")
                        : (string.IsNullOrWhiteSpace(lastError)
                            ? T("کانفیگ جدیدی در فایل یافت نشد.", "No new configs found in file.")
                            : lastError),
                    "StatusFailBrush");
            }
        }
        finally
        {
            if (ImportConfigFileBtn != null) ImportConfigFileBtn.IsEnabled = true;
        }
    }

    private (int Added, bool HitCap) MergeImportedConfigs(IReadOnlyList<ImportedProxyEntry> entries)
    {
        _settings.ProxyConfigs ??= new List<ProxyConfigEntry>();
        var existing = new HashSet<string>(
            _settings.ProxyConfigs.Select(p => (p.UriOrJson ?? string.Empty).Trim()),
            StringComparer.Ordinal);

        int added = 0;
        bool hitCap = false;
        foreach (var entry in entries)
        {
            string payload = (entry.UriOrJson ?? string.Empty).Trim();
            if (payload.Length == 0 || !existing.Add(payload))
            {
                continue;
            }
            if (_settings.ProxyConfigs.Count >= SettingsStore.MaxStoredConfigs)
            {
                hitCap = true;
                break;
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
        return (added, hitCap);
    }

    private async void PingAllConfigsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isPingingAll)
        {
            _pingAllCts?.Cancel();
            return;
        }

        var snapshot = (_settings.ProxyConfigs ?? new List<ProxyConfigEntry>()).ToList();
        if (snapshot.Count == 0)
        {
            SetConfigsStatus(T("کانفیگی برای پینگ وجود ندارد.", "No configs to ping."), "StatusWarnBrush");
            return;
        }

        _isPingingAll = true;
        _pingAllCts?.Dispose();
        _pingAllCts = new CancellationTokenSource();
        var token = _pingAllCts.Token;

        if (PingAllConfigsBtn != null) PingAllConfigsBtn.Content = T("توقف پینگ", "Stop Ping");
        if (ConfigPingProgressPanel != null) ConfigPingProgressPanel.Visibility = Visibility.Visible;
        if (ConfigPingProgressBar != null) ConfigPingProgressBar.Value = 0;
        if (ConfigPingProgressText != null) ConfigPingProgressText.Text = T($"در حال پینگ: 0 / {snapshot.Count}", $"Pinging: 0 / {snapshot.Count}");
        if (ClearConfigsBtn != null) ClearConfigsBtn.IsEnabled = false;
        if (RemoveFailedConfigsBtn != null) RemoveFailedConfigsBtn.IsEnabled = false;

        try
        {
            var progress = new Progress<(int Completed, int Total)>(p =>
            {
                if (ConfigPingProgressBar != null && p.Total > 0)
                {
                    ConfigPingProgressBar.Value = (p.Completed * 100.0) / p.Total;
                }
                if (ConfigPingProgressText != null)
                {
                    ConfigPingProgressText.Text = T($"در حال پینگ: {p.Completed} / {p.Total}", $"Pinging: {p.Completed} / {p.Total}");
                }
            });

            var results = await ProxyPingService.PingAllAsync(snapshot, 2000, 48, progress, token);
            foreach (var cfg in snapshot)
            {
                if (results.TryGetValue(cfg.Id, out long rtt))
                {
                    cfg.PingMs = rtt;
                }
            }

            var sorted = ProxyPingService.SortByPing(snapshot);
            _settings.ProxyConfigs = sorted;
            var fastest = sorted.FirstOrDefault(c => c.PingMs is > 0);
            if (fastest != null && !_isConnected && Volatile.Read(ref _isProcessing) == 0)
            {
                _settings.ActiveProxyId = fastest.Id;
            }
            SettingsStore.SaveSettings(_settings);

            int alive = sorted.Count(c => c.PingMs is > 0);
            SetConfigsStatus(
                T($"پینگ {sorted.Count} کانفیگ کامل شد: {alive} سالم (مرتب‌شده بر اساس کمترین پینگ).", $"Pinged {sorted.Count} config(s): {alive} alive, sorted fastest first."),
                alive > 0 ? "StatusOkBrush" : "StatusWarnBrush");
            UpdateIdleStrategyBadgeForConfigs();
        }
        catch (OperationCanceledException)
        {
            SetConfigsStatus(T("پینگ متوقف شد.", "Ping cancelled."), "SecondaryTextBrush");
        }
        catch (Exception ex)
        {
            SetConfigsStatus(ex.Message, "StatusFailBrush");
        }
        finally
        {
            _isPingingAll = false;
            if (PingAllConfigsBtn != null) PingAllConfigsBtn.Content = T("پینگ و سورت", "Ping & Sort");
            if (ConfigPingProgressPanel != null) ConfigPingProgressPanel.Visibility = Visibility.Collapsed;
            RefreshConfigsList();
        }
    }

    private void RemoveFailedConfigsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isConnected || Volatile.Read(ref _isProcessing) != 0 || _isPingingAll)
        {
            return;
        }

        int before = _settings.ProxyConfigs.Count;
        _settings.ProxyConfigs.RemoveAll(c => c.PingMs == -1);
        int removed = before - _settings.ProxyConfigs.Count;
        if (removed <= 0)
        {
            return;
        }

        if (!_settings.ProxyConfigs.Any(c => string.Equals(c.Id, _settings.ActiveProxyId, StringComparison.OrdinalIgnoreCase)))
        {
            _settings.ActiveProxyId = _settings.ProxyConfigs.FirstOrDefault()?.Id ?? string.Empty;
        }
        if (_settings.ProxyConfigs.Count == 0)
        {
            _settings.CustomProxyEnabled = false;
        }
        SettingsStore.SaveSettings(_settings);
        SyncConfigsControls();
        SetConfigsStatus(T($"{removed} کانفیگ ناموفق حذف شد.", $"Removed {removed} failed config(s)."), "StatusOkBrush");
    }

    private void ClearConfigsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isConnected || Volatile.Read(ref _isProcessing) != 0 || _isPingingAll)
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

    private void ConfigSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ConfigSearchWatermark != null && ConfigSearchBox != null)
        {
            ConfigSearchWatermark.Visibility = string.IsNullOrEmpty(ConfigSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
        RefreshConfigsList();
    }

    private void ConfigsDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void ConfigsDropZone_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            var (allEntries, lastErr) = await Task.Run(() =>
            {
                var list = new List<ImportedProxyEntry>();
                string errText = string.Empty;
                foreach (string f in files)
                {
                    if (ProxyFileImporter.TryImportFile(f, out var imported, out string err) && imported != null)
                    {
                        list.AddRange(imported.Entries);
                    }
                    else
                    {
                        errText = err;
                    }
                }
                return (list, errText);
            });

            var (added, hitCap) = MergeImportedConfigs(allEntries);
            SetConfigsStatus(
                added > 0
                    ? (hitCap ? T($"{added} کانفیگ اضافه شد (سقف ۵۰۰۰ پر شد).", $"Imported {added} config(s) (5,000 limit reached).") : T($"{added} کانفیگ اضافه شد.", $"Imported {added} config(s)."))
                    : (string.IsNullOrWhiteSpace(lastErr) ? T("کانفیگ جدیدی یافت نشد.", "No new configs found.") : lastErr),
                added > 0 ? "StatusOkBrush" : "StatusFailBrush");
        }
        else if (e.Data.GetDataPresent(DataFormats.UnicodeText) && e.Data.GetData(DataFormats.UnicodeText) is string txt)
        {
            e.Handled = true;
            await AddConfigsFromTextAsync(txt, "Dropped");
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

    private Brush ResolveBrush(string key, Brush fallback) =>
        TryFindResource(key) as Brush ?? fallback;

    private void RefreshConfigsList()
    {
        if (ConfigsListBox == null)
        {
            return;
        }

        if (ConfigsListBox.ItemsSource == null)
        {
            ConfigsListBox.ItemsSource = _configRows;
        }

        var configs = _settings.ProxyConfigs ?? new List<ProxyConfigEntry>();
        bool canEdit = !_isConnected && Volatile.Read(ref _isProcessing) == 0 && !_isPingingAll;

        if (ConfigsCountBadgeText != null)
        {
            ConfigsCountBadgeText.Text = $"{configs.Count} / {SettingsStore.MaxStoredConfigs}";
        }
        if (ClearConfigsBtn != null)
        {
            ClearConfigsBtn.IsEnabled = configs.Count > 0 && canEdit;
        }
        if (PingAllConfigsBtn != null)
        {
            PingAllConfigsBtn.IsEnabled = configs.Count > 0 || _isPingingAll;
        }
        if (RemoveFailedConfigsBtn != null)
        {
            bool hasFailed = configs.Any(c => c.PingMs == -1);
            RemoveFailedConfigsBtn.Visibility = hasFailed ? Visibility.Visible : Visibility.Collapsed;
            RemoveFailedConfigsBtn.IsEnabled = hasFailed && canEdit;
        }

        string query = (ConfigSearchBox?.Text ?? string.Empty).Trim();
        var filtered = query.Length == 0
            ? configs
            : configs.Where(c =>
                c.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.ProtocolLabel.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        if (ConfigsEmptyText != null)
        {
            ConfigsEmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        ConfigsListBox.Visibility = filtered.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        bool en = IsEnglish;
        FlowDirection dir = en ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        Brush accentBrush = ResolveBrush("AccentBrush", Brushes.RoyalBlue);
        Brush borderBrush = ResolveBrush("ControlBorderBrush", Brushes.Gray);
        Brush okBrush = ResolveBrush("StatusOkBrush", Brushes.SeaGreen);
        Brush warnBrush = ResolveBrush("StatusWarnBrush", Brushes.DarkOrange);
        Brush failBrush = ResolveBrush("StatusFailBrush", Brushes.IndianRed);
        Brush orangeBrush = new SolidColorBrush(Color.FromRgb(234, 88, 12));

        string activeLabel = T("فعال", "Active");
        string selectLabel = T("انتخاب", "Select");
        string testLabel = T("تست", "Test");
        string deleteLabel = T("حذف", "Delete");
        string timeoutLabel = T("تایم‌اوت", "Timeout");

        _configRows.Clear();
        foreach (var entry in filtered)
        {
            bool isActive = string.Equals(entry.Id, _settings.ActiveProxyId, StringComparison.OrdinalIgnoreCase);
            bool isTesting = _configTestingIds.Contains(entry.Id);

            string pingText = string.Empty;
            Brush pingBrush = borderBrush;
            Visibility pingVis = Visibility.Collapsed;
            if (entry.PingMs.HasValue)
            {
                pingVis = Visibility.Visible;
                long ms = entry.PingMs.Value;
                if (ms < 0)
                {
                    pingText = timeoutLabel;
                    pingBrush = failBrush;
                }
                else
                {
                    pingText = $"{ms} ms";
                    pingBrush = ms < 180 ? okBrush : (ms < 400 ? warnBrush : orangeBrush);
                }
            }

            string testText = string.Empty;
            Brush testBrush = okBrush;
            Visibility testVis = Visibility.Collapsed;
            if (_configTestResults.TryGetValue(entry.Id, out var testRes))
            {
                testVis = Visibility.Visible;
                testBrush = testRes.Ok ? okBrush : failBrush;
                testText = testRes.Ok
                    ? T($"تست موفق \u2022 {testRes.Message}", $"OK \u2022 {testRes.Message}")
                    : T($"ناموفق: {testRes.Message}", $"Failed: {testRes.Message}");
            }

            _configRows.Add(new ConfigRowVm
            {
                Id = entry.Id,
                Entry = entry,
                Name = entry.Name,
                ProtocolLabel = string.IsNullOrWhiteSpace(entry.ProtocolLabel) ? "PROXY" : entry.ProtocolLabel.ToUpperInvariant(),
                CardFlowDirection = dir,
                CardBorderBrush = isActive ? accentBrush : borderBrush,
                CardBorderThickness = new Thickness(isActive ? 2 : 1),
                PingText = pingText,
                PingBadgeBrush = pingBrush,
                PingBadgeVisibility = pingVis,
                ActiveBadgeText = activeLabel,
                ActiveBadgeVisibility = isActive ? Visibility.Visible : Visibility.Collapsed,
                TestResultText = testText,
                TestResultBrush = testBrush,
                TestResultVisibility = testVis,
                SelectBtnText = selectLabel,
                SelectBtnVisibility = isActive ? Visibility.Collapsed : Visibility.Visible,
                TestBtnText = isTesting ? "..." : testLabel,
                DeleteBtnText = deleteLabel,
                CanEdit = canEdit,
                CanTest = !isTesting
            });
        }
    }

    private void SelectConfigRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ConfigRowVm vm) return;
        if (_isConnected || Volatile.Read(ref _isProcessing) != 0 || _isPingingAll) return;

        _settings.ActiveProxyId = vm.Id;
        SettingsStore.SaveSettings(_settings);
        RefreshConfigsList();
        UpdateIdleStrategyBadgeForConfigs();
    }

    private async void TestConfigRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ConfigRowVm vm) return;
        await TestSingleConfigAsync(vm.Entry);
    }

    private void DeleteConfigRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ConfigRowVm vm) return;
        if (_isConnected || Volatile.Read(ref _isProcessing) != 0 || _isPingingAll) return;

        _settings.ProxyConfigs?.RemoveAll(p => string.Equals(p.Id, vm.Id, StringComparison.OrdinalIgnoreCase));
        _configTestResults.Remove(vm.Id);
        if (string.Equals(_settings.ActiveProxyId, vm.Id, StringComparison.OrdinalIgnoreCase))
        {
            _settings.ActiveProxyId = _settings.ProxyConfigs?.FirstOrDefault()?.Id ?? string.Empty;
        }
        if ((_settings.ProxyConfigs?.Count ?? 0) == 0)
        {
            _settings.CustomProxyEnabled = false;
        }
        SettingsStore.SaveSettings(_settings);
        SyncConfigsControls();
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