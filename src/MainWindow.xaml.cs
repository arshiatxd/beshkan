namespace Beshkan;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Beshkan.Models;
using Beshkan.Services;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private List<GameEntry> _games;
    private List<GameEntry> _socialApps;
    private string _coreDir = string.Empty;
    private string _enginePath = string.Empty;
    private string _proxyPath = string.Empty;
    private string _discordListPath = string.Empty;
    private readonly CleanDnsService _dnsService;
    private readonly SocksRelayService _socksRelay;
    private readonly GatewayVerifier _verifier;
    private readonly SoundPlayerService _soundPlayer;
    private readonly UdpDesyncService _udpDesync;
    private readonly KernelShieldService _kernelShield;
    private readonly CustomProxyService _customProxy = new();
    private readonly CustomProxyService _smartTunnelProxy = new();
    private readonly TunnelStallDetector _smartTunnelStall = new();
    private readonly DiagnosticLogger _diag = new();
    private IspProfile _activeIspProfile = IspProfileService.Profiles[0];
    private int _rotatingSmartTunnel;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private int _isProcessing;
    private bool _isConnected;
    private bool _shutdownComplete;
    private volatile bool _tunnelLayerBlocked;
    private CancellationTokenSource? _connectCts;
    private CancellationTokenSource? _pingCts;
    private string _activeStrategyName = BypassCatalog.IranStrategies[0].Name;
    private string? _connectedWarningDetail;
    private Process? _proxyProcess;
    private Process? _tunnelProcess;
    private System.Net.IPEndPoint? _dnsRedirectEndpoint;

    private sealed record TargetVerificationSummary(
        bool AllPassed,
        int Score,
        int PassedCount,
        int TotalCount,
        long LatencyMs,
        string FailureDetail,
        IReadOnlyList<string> FailedTargets);

    public MainWindow()
    {
        InitializeComponent();
        InitializeDirectories();

        _settings = SettingsStore.LoadSettings();
        _games = SettingsStore.LoadGames();
        _socialApps = SettingsStore.LoadSocialApps();

        _dnsService = new CleanDnsService();
        _socksRelay = new SocksRelayService(_dnsService, 1080);
        _verifier = new GatewayVerifier(_dnsService, 1080);
        _soundPlayer = new SoundPlayerService();
        _udpDesync = new UdpDesyncService();
        _kernelShield = new KernelShieldService();

        InitializeVisuals();
        SetupSystemTray();

        Loaded += OnWindowLoaded;
        Closing += MainWindow_Closing;
    }

    private void InitializeDirectories()
    {
        string localCore = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Core");
        _coreDir = Directory.Exists(localCore)
            ? localCore
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Beshkan", "Core");

        if (!Directory.Exists(_coreDir))
        {
            try
            {
                Directory.CreateDirectory(_coreDir);
            }
            catch
            {
            }
        }

        _proxyPath = Path.Combine(_coreDir, "ciadpi.exe");
        _enginePath = Path.Combine(_coreDir, "BeshkanEngine.exe");
        _discordListPath = Path.Combine(_coreDir, "discord-list.txt");
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Task.Run(() =>
        {
            SystemUtilities.CleanupLegacyArtifacts();
            SystemUtilities.DisablePacProxy();
        });

        _ = CheckForUpdatesAsync(manual: false);
    }

    private List<GameEntry> GetSelectedGames()
    {
        var selectedIds = new HashSet<string>(_settings.SelectedGameIds, StringComparer.OrdinalIgnoreCase);
        var active = new List<GameEntry>();
        foreach (var game in _games)
        {
            if (selectedIds.Contains(game.Id))
            {
                active.Add(game);
            }
        }
        return active;
    }

    private void SyncSelectedGames(bool persist = true)
    {
        var validIds = new HashSet<string>(_games.Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
        var pruned = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in _settings.SelectedGameIds)
        {
            if (!string.IsNullOrWhiteSpace(id) && validIds.Contains(id) && seen.Add(id))
            {
                pruned.Add(id);
            }
        }
        _settings.SelectedGameIds = pruned;
        _settings.SelectedGameId = pruned.Count > 0 ? pruned[0] : string.Empty;

        var active = GetSelectedGames();
        if (active.Count == 0)
        {
            GameSelectorLabel.FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            GameSelectorLabel.Text = T("بازی‌ها: بدون انتخاب", "Games: None selected");
        }
        else if (active.Count == 1)
        {
            GameSelectorLabel.FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            GameSelectorLabel.Text = IsEnglish ? $"Game: {active[0].Name}" : $"بازی: \u2066{active[0].Name}\u2069";
        }
        else
        {
            string preview = string.Join(", ", active.Take(2).Select(g => g.Name));
            string extra = active.Count > 2 ? $" +{active.Count - 2}" : string.Empty;
            GameSelectorLabel.FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            GameSelectorLabel.Text = IsEnglish ? $"Games ({active.Count}): {preview}{extra}" : $"بازی‌ها ({active.Count}): \u2066{preview}{extra}\u2069";
        }

        UpdateGameStatusBanner();

        if (persist)
        {
            SettingsStore.SaveSettings(_settings);
        }
    }

    private void SelectGame(GameEntry? game, bool persist = true)
    {
        if (game == null)
        {
            _settings.SelectedGameIds.Clear();
            _settings.SelectedGameId = string.Empty;
        }
        else if (!_settings.SelectedGameIds.Contains(game.Id, StringComparer.OrdinalIgnoreCase))
        {
            _settings.SelectedGameIds.Add(game.Id);
        }

        SyncSelectedGames(persist);
    }

    private List<GameEntry> GetSelectedSocialApps()
    {
        var selectedIds = new HashSet<string>(_settings.SelectedSocialIds, StringComparer.OrdinalIgnoreCase);
        var active = new List<GameEntry>();
        foreach (var app in _socialApps)
        {
            if (selectedIds.Contains(app.Id))
            {
                active.Add(app);
            }
        }
        return active;
    }

    private void SyncSelectedSocialApps(bool persist = true)
    {
        var validIds = new HashSet<string>(_socialApps.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        var pruned = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in _settings.SelectedSocialIds)
        {
            if (!string.IsNullOrWhiteSpace(id) && validIds.Contains(id) && seen.Add(id))
            {
                pruned.Add(id);
            }
        }
        _settings.SelectedSocialIds = pruned;

        var active = GetSelectedSocialApps();
        if (active.Count == 0)
        {
            SocialSelectorLabel.FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            SocialSelectorLabel.Text = T("شبکه‌های اجتماعی و API: بدون انتخاب", "Social & API: None selected");
        }
        else if (active.Count == 1)
        {
            SocialSelectorLabel.FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            SocialSelectorLabel.Text = IsEnglish ? $"Social/API: {active[0].Name}" : $"اجتماعی / API: \u2066{active[0].Name}\u2069";
        }
        else
        {
            string preview = string.Join(", ", active.Take(2).Select(a => a.Name));
            string extra = active.Count > 2 ? $" +{active.Count - 2}" : string.Empty;
            SocialSelectorLabel.FlowDirection = IsEnglish ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            SocialSelectorLabel.Text = IsEnglish ? $"Social/API ({active.Count}): {preview}{extra}" : $"اجتماعی / API ({active.Count}): \u2066{preview}{extra}\u2069";
        }

        UpdateSocialStatusBanner();

        if (persist)
        {
            SettingsStore.SaveSettings(_settings);
        }
    }

    private async void HandControl_Click(object sender, RoutedEventArgs e)
    {
        if (_isConnected)
        {
            try
            {
                await StopTunnelAsync();
            }
            catch
            {
                SetUiFailedState(T("در قطع اتصال خطایی رخ داد.", "Failed to disconnect cleanly."));
            }
            return;
        }

        if (Interlocked.CompareExchange(ref _isProcessing, 1, 0) == 1)
        {
            CancelConnection();
            return;
        }

        try
        {
            await StartTunnelAsync();
        }
        finally
        {
            Interlocked.Exchange(ref _isProcessing, 0);
        }
    }

    private void CancelConnection()
    {
        try
        {
            _connectCts?.Cancel();
        }
        catch
        {
        }
    }

    private async Task StartTunnelAsync()
    {
        var selectedGames = GetSelectedGames();
        var selectedSocial = GetSelectedSocialApps();
        bool hasSelectedGameDomains = selectedGames.Any(g => g.Domains != null && g.Domains.Count > 0);
        bool hasSelectedSocialDomains = selectedSocial.Any(s => s.Domains != null && s.Domains.Count > 0);

        if (!_settings.CustomProxyEnabled && !_settings.DiscordEnabled && !hasSelectedGameDomains && !hasSelectedSocialDomains)
        {
            SetUiFailedState(selectedGames.Count == 0
                ? T("برای اتصال، دیسکورد را روشن کنید یا یک بازی / برنامه / API انتخاب نمایید.", "Enable Discord or select a game, app, or API to connect.")
                : T("برای موارد انتخاب‌شده هنوز شبکه یا پلتفرمی تنظیم نشده است؛ آن‌ها را ویرایش کنید یا دیسکورد را روشن نمایید.", "Selected items have no endpoints configured; edit them or enable Discord."));
            return;
        }

        SetUiConnectingState(T("آماده‌سازی ترافیک...", "Preparing tunnel..."));

        _connectCts?.Dispose();
        _connectCts = new CancellationTokenSource();
        var token = _connectCts.Token;

        if (_settings.CustomProxyEnabled)
        {
            await StartCustomProxyTunnelAsync(selectedGames, selectedSocial, token);
            return;
        }

        try
        {
            var activeDomains = await Task.Run(() =>
            {
                _socksRelay.BackendPort = 0;
                _socksRelay.SecondaryTunnelPort = 0;
                _socksRelay.ClearTunnelFailoverHosts();
                _socksRelay.AutoFailoverToSecondary = _settings.AutoFailoverToTunnel;
                StopProcessesAndDriverSync();
                _socksRelay.Stop();
                _dnsService.ClearCache();
                SystemUtilities.CleanupLegacyArtifacts();

                var domains = DomainListBuilder.BuildActiveDomains(_discordListPath, _settings.DiscordEnabled, selectedGames, selectedSocial);
                DomainListBuilder.WriteActiveList(_coreDir, domains);

                if (_settings.DiscordEnabled)
                {
                    SystemUtilities.DeployDiscordBridge(_coreDir);
                }
                else
                {
                    SystemUtilities.CleanupDiscordBridge();
                }

                Thread.Sleep(200);
                SystemUtilities.FlushDnsCache();
                return domains;
            }, token);

            token.ThrowIfCancellationRequested();

            var activeIsp = string.Equals(_settings.SelectedIspId, "auto", StringComparison.OrdinalIgnoreCase)
                ? await IspProfileService.DetectIspAsync(token)
                : IspProfileService.GetProfile(_settings.SelectedIspId);
            _activeIspProfile = activeIsp;
            _smartTunnelStall.Reset();
            UpdateIspBadgeUi(activeIsp);
            _dnsService.SetPreferredAntiSanctionDns(activeIsp.PreferredAntiSanctionDns);

            string targetsSummary = BuildTargetsLogSummary(selectedGames, selectedSocial, activeDomains.Count);
            _diag.BeginSession("0.4.0", "Direct DPI", $"{activeIsp.ShortName} (selected={_settings.SelectedIspId})", targetsSummary);

            if (activeDomains.Count == 0)
            {
                _diag.SetStatus("Failed: no active domains");
                SetUiFailedState(T("هیچ سرور معتبری برای اتصال یافت نشد. پلتفرم یا دامنه‌ها را بررسی کنید.", "No valid endpoints found. Check your selected platform or domains."));
                return;
            }

            try
            {
                await EnsureRelayListeningAsync(token);
            }
            catch (InvalidOperationException)
            {
                _diag.SetStatus("Failed: port 1080 busy");
                SetUiFailedState(T("پورت محلی 1080 توسط برنامه دیگری اشغال است. برنامه رقیب را ببندید و دوباره تلاش کنید.", "Local port 1080 is already in use. Close the conflicting app and retry."));
                return;
            }

            var sysDnsProbeTask = _dnsService.ProbeSystemDnsAsync("discord.com", token);
            var mediaDnsProbeTask = _settings.DiscordEnabled
                ? _dnsService.ProbeSystemDnsAsync("latency.discord.media", token)
                : null;
            var yandexProbeTask = CleanDnsService.ProbeUdpDnsServerAsync("77.88.8.8", 1253, token);
            var openDnsProbeTask = CleanDnsService.ProbeUdpDnsServerAsync("208.67.222.222", 5353, token);
            bool needsAntiSanction = activeDomains.Any(CleanDnsService.IsSanctionBypassDomain);
            var antiSanctionTask = needsAntiSanction
                ? _dnsService.ProbeAntiSanctionDnsAsync(token)
                : null;
            var probeTasks = new List<Task>(5) { sysDnsProbeTask, yandexProbeTask, openDnsProbeTask };
            if (mediaDnsProbeTask != null)
            {
                probeTasks.Add(mediaDnsProbeTask);
            }
            if (antiSanctionTask != null)
            {
                probeTasks.Add(antiSanctionTask);
            }
            await Task.WhenAll(probeTasks);
            bool sysDnsClean = sysDnsProbeTask.Result.IsClean;
            bool mediaDnsClean = mediaDnsProbeTask == null || mediaDnsProbeTask.Result.IsClean;
            bool dnsAllClean = sysDnsClean && mediaDnsClean;
            bool yandex1253Ok = yandexProbeTask.Result;
            bool openDns5353Ok = openDnsProbeTask.Result;
            System.Net.IPEndPoint? detectedDnsRedirect = null;
            if (!dnsAllClean)
            {
                detectedDnsRedirect = await _dnsService.ProbeWorkingDnsRedirectAsync("discord.com", token);
            }
            _dnsRedirectEndpoint = detectedDnsRedirect;
            _diag.SetDnsProbe($"sysClean={dnsAllClean} ({sysDnsProbeTask.Result.Summary}) | yandex1253={yandex1253Ok} | opendns5353={openDns5353Ok} | redirect={detectedDnsRedirect?.ToString() ?? "none"} | antiSanction={_dnsService.HasWorkingAntiSanctionDns}");

            var orderedStrategies = IspProfileService.OrderStrategiesForIsp(activeIsp.Id, _settings.LastWorkingStrategyName);
            bool telegramSelected = selectedSocial.Any(s => string.Equals(s.Id, "telegram", StringComparison.OrdinalIgnoreCase));
            bool aiOrSpotifySelected = selectedSocial.Any(s => s.Id is "chatgpt" or "gemini" or "claude" or "devapis" or "spotify");
            bool kernelActive = _kernelShield.Start(
                _coreDir,
                activeDomains,
                _dnsService,
                () => _socksRelay.BackendPort,
                orderedStrategies[0].KernelProfile,
                telegramSelected);
            _diag.Log("KERNEL", $"active={kernelActive} tcp={_kernelShield.IsTcpDesyncActive} quic={_kernelShield.IsQuicDropActive} splitDns={_kernelShield.IsSplitDnsActive} err={_kernelShield.LastErrorCode}");

            bool verified = false;
            long latency = 0;
            int connectedBackendPort = 0;
            bool connectedEngineEnabled = false;
            string? warningDetail = null;
            string failureDetail = T("اتصال برقرار نشد. شبکه مسدود یا با اختلال شدید روبروست.", "Connection failed. The network appears heavily filtered.");

            BypassStrategy? bestPartialStrategy = null;
            string bestPartialEngineArgs = string.Empty;
            TargetVerificationSummary? bestPartialSummary = null;

            foreach (var strategy in orderedStrategies)
            {
                token.ThrowIfCancellationRequested();

                SetUiConnectingState(strategy.Name);
                var stepSw = Stopwatch.StartNew();

                int backendPort = SocksRelayService.ReserveFreeLoopbackPort();
                _socksRelay.BackendPort = backendPort;
                bool isXrayFrag = strategy.XrayFragment != null;
                string engineKind = isXrayFrag ? "Xray-Fragment" : "ByeDPI";

                string adaptedEngineArgs = kernelActive
                    ? string.Empty
                    : SystemUtilities.AdaptEngineArgumentsForIsp(strategy.EngineArguments, yandex1253Ok, openDns5353Ok, detectedDnsRedirect);

                bool proxyAlive;
                string launchErr = string.Empty;
                if (isXrayFrag)
                {
                    StopProcess(ref _proxyProcess);
                    if (kernelActive)
                    {
                        _kernelShield.UpdateProfile(strategy.KernelProfile);
                    }
                    string fragJson = SmartTunnelService.BuildFreedomFragmentXrayConfigJson(strategy.XrayFragment!, backendPort);
                    var (xOk, xErr) = await _customProxy.StartRawConfigAsync(_coreDir, fragJson, backendPort, token);
                    proxyAlive = xOk && _customProxy.IsRunning;
                    launchErr = xErr;
                }
                else
                {
                    _customProxy.Stop();
                    if (kernelActive)
                    {
                        _kernelShield.UpdateProfile(strategy.KernelProfile);
                        LaunchProxyOnly(strategy, backendPort);
                        await WaitForPortAsync(backendPort, 450, token);
                    }
                    else
                    {
                        LaunchEngines(strategy, backendPort, adaptedEngineArgs);
                        await Task.Delay(750, token);
                    }

                    if (_tunnelLayerBlocked)
                    {
                        StopProcess(ref _tunnelProcess);
                    }

                    proxyAlive = IsEngineAlive(_proxyProcess);
                }

                bool engineEnabled = kernelActive || (!isXrayFrag && !string.IsNullOrWhiteSpace(adaptedEngineArgs) && File.Exists(_enginePath));
                if (!proxyAlive)
                {
                    stepSw.Stop();
                    _diag.RecordAttempt(strategy.Name, engineKind, stepSw.ElapsedMilliseconds, false, string.IsNullOrWhiteSpace(launchErr) ? "engine exited" : launchErr);
                    _socksRelay.BackendPort = 0;
                    await Task.Run(() =>
                    {
                        _customProxy.Stop();
                        if (kernelActive)
                        {
                            StopProcess(ref _proxyProcess);
                        }
                        else
                        {
                            StopProcessesAndDriverSync();
                        }
                        Thread.Sleep(150);
                    });
                    continue;
                }

                var summary = await VerifyActiveTargetsAsync(selectedGames, selectedSocial, token);
                stepSw.Stop();

                if (_tunnelLayerBlocked && IsEngineAlive(_tunnelProcess))
                {
                    StopProcess(ref _tunnelProcess);
                }

                _diag.RecordAttempt(
                    strategy.Name,
                    engineKind,
                    stepSw.ElapsedMilliseconds,
                    summary.AllPassed,
                    summary.AllPassed
                        ? $"passed {summary.PassedCount}/{summary.TotalCount} ({summary.LatencyMs}ms)"
                        : $"passed {summary.PassedCount}/{summary.TotalCount}; {summary.FailureDetail}");

                if (summary.AllPassed)
                {
                    verified = true;
                    latency = summary.LatencyMs;
                    connectedBackendPort = backendPort;
                    connectedEngineEnabled = engineEnabled;
                    _activeStrategyName = strategy.Name;
                    break;
                }

                if (summary.PassedCount > 0 && (bestPartialSummary == null || summary.Score > bestPartialSummary.Score))
                {
                    bestPartialStrategy = strategy;
                    bestPartialEngineArgs = adaptedEngineArgs;
                    bestPartialSummary = summary;
                }

                failureDetail = BuildFailureMessage(summary);
                _socksRelay.BackendPort = 0;
                await Task.Run(() =>
                {
                    _customProxy.Stop();
                    if (kernelActive)
                    {
                        StopProcess(ref _proxyProcess);
                    }
                    else
                    {
                        StopProcessesAndDriverSync();
                    }
                    Thread.Sleep(150);
                    SystemUtilities.FlushDnsCache();
                });
            }

            if (!verified && bestPartialStrategy != null && bestPartialSummary != null && bestPartialSummary.PassedCount > 0)
            {
                token.ThrowIfCancellationRequested();
                SetUiConnectingState(bestPartialStrategy.Name);

                int bestPort = SocksRelayService.ReserveFreeLoopbackPort();
                _socksRelay.BackendPort = bestPort;
                bool bestIsXray = bestPartialStrategy.XrayFragment != null;
                bool proxyAlive;
                if (bestIsXray)
                {
                    StopProcess(ref _proxyProcess);
                    if (kernelActive)
                    {
                        _kernelShield.UpdateProfile(bestPartialStrategy.KernelProfile);
                    }
                    string fragJson = SmartTunnelService.BuildFreedomFragmentXrayConfigJson(bestPartialStrategy.XrayFragment!, bestPort);
                    var (xOk, _) = await _customProxy.StartRawConfigAsync(_coreDir, fragJson, bestPort, token);
                    proxyAlive = xOk && _customProxy.IsRunning;
                }
                else
                {
                    _customProxy.Stop();
                    if (kernelActive)
                    {
                        _kernelShield.UpdateProfile(bestPartialStrategy.KernelProfile);
                        LaunchProxyOnly(bestPartialStrategy, bestPort);
                        await WaitForPortAsync(bestPort, 450, token);
                    }
                    else
                    {
                        LaunchEngines(bestPartialStrategy, bestPort, bestPartialEngineArgs);
                        await Task.Delay(750, token);
                    }

                    if (_tunnelLayerBlocked)
                    {
                        StopProcess(ref _tunnelProcess);
                    }

                    proxyAlive = IsEngineAlive(_proxyProcess);
                }

                bool engineEnabled = kernelActive || (!bestIsXray && !string.IsNullOrWhiteSpace(bestPartialEngineArgs) && File.Exists(_enginePath));
                if (proxyAlive)
                {
                    verified = true;
                    latency = Math.Max(1, bestPartialSummary.LatencyMs);
                    connectedBackendPort = bestPort;
                    connectedEngineEnabled = engineEnabled;
                    _activeStrategyName = bestPartialStrategy.Name;
                    warningDetail = BuildPartialWarningMessage(bestPartialSummary.FailedTargets);
                }
                else
                {
                    _socksRelay.BackendPort = 0;
                    await Task.Run(StopProcessesAndDriverSync);
                }
            }

            if (!verified && _settings.SmartHybridTunnelEnabled && _settings.AutoFailoverToTunnel)
            {
                SetUiConnectingState($"{activeIsp.ShortName} \u2022 WARP / Fallback");
                var (tOk, tPort, tLabel, tLat, tErr) = await SmartTunnelService.StartSmartTunnelAsync(
                    _coreDir,
                    _settings,
                    activeIsp,
                    null,
                    _smartTunnelProxy,
                    token);
                if (tOk)
                {
                    _socksRelay.SecondaryTunnelPort = tPort;
                    verified = true;
                    latency = Math.Max(1, tLat);
                    _activeStrategyName = $"{activeIsp.ShortName} \u2022 {tLabel}";
                    warningDetail = null;
                    _diag.SetSmartTunnel($"Failover OK: {tLabel} port={tPort} ({latency}ms)");
                    SettingsStore.SaveSettings(_settings);
                }
                else
                {
                    _diag.SetSmartTunnel($"Failover FAIL: {tErr}");
                    failureDetail = $"{failureDetail} ({tErr})";
                }
            }

            token.ThrowIfCancellationRequested();

            bool hasAlive = IsEngineAlive(_proxyProcess) || _customProxy.IsRunning || _smartTunnelProxy.IsRunning;

            if (verified && hasAlive)
            {
                if (_settings.SmartHybridTunnelEnabled && !_smartTunnelProxy.IsRunning && (telegramSelected || aiOrSpotifySelected || (warningDetail != null && _settings.AutoFailoverToTunnel)))
                {
                    SetUiConnectingState($"{activeIsp.ShortName} \u2022 WARP / Fallback");
                    var (tOk, tPort, tLabel, _, tErr) = await SmartTunnelService.StartSmartTunnelAsync(
                        _coreDir,
                        _settings,
                        activeIsp,
                        _socksRelay.BackendPort > 0 ? _socksRelay.ListenPort : null,
                        _smartTunnelProxy,
                        token);
                    if (tOk)
                    {
                        _socksRelay.SecondaryTunnelPort = tPort;
                        _diag.SetSmartTunnel($"Hybrid OK: {tLabel} port={tPort}");
                        if (warningDetail != null && bestPartialSummary != null)
                        {
                            foreach (var app in selectedGames.Concat(selectedSocial))
                            {
                                if (bestPartialSummary.FailedTargets.Any(f => string.Equals(f, app.Name, StringComparison.OrdinalIgnoreCase)))
                                {
                                    foreach (var d in app.Domains ?? new List<string>())
                                    {
                                        _socksRelay.MarkHostForTunnelFailover(d);
                                    }
                                }
                            }
                            warningDetail = null;
                        }
                        _activeStrategyName = $"{_activeStrategyName} + {tLabel}";
                        SettingsStore.SaveSettings(_settings);
                    }
                    else
                    {
                        _diag.SetSmartTunnel($"Hybrid skipped: {tErr}");
                    }
                }

                _isConnected = true;
                if (IsEngineAlive(_proxyProcess) || _customProxy.IsRunning)
                {
                    _settings.LastWorkingStrategyName = _activeStrategyName.Split(" + ")[0];
                    if (IsEngineAlive(_proxyProcess))
                    {
                        AttachEngineExitWatcher(_proxyProcess!);
                    }
                }
                _diag.SetStatus($"Connected ({latency}ms)", _activeStrategyName);
                SettingsStore.SaveSettings(_settings);

                if (IsEngineAlive(_tunnelProcess))
                {
                    AttachTunnelDriverExitWatcher(_tunnelProcess!);
                }

                bool engineHandlesDns = _dnsRedirectEndpoint != null &&
                    (_kernelShield.IsSplitDnsActive || (!kernelActive && connectedEngineEnabled && IsEngineAlive(_tunnelProcess)));
                _udpDesync.Start(_coreDir, engineHandlesDns ? null : _dnsRedirectEndpoint);

                if (connectedBackendPort > 0)
                {
                    if (_settings.DiscordEnabled)
                    {
                        _ = _dnsService.PrewarmAsync(connectedBackendPort, CancellationToken.None);
                    }

                    var extraWarm = activeDomains
                        .Where(d => !d.Contains("discord", StringComparison.OrdinalIgnoreCase))
                        .Take(24)
                        .ToArray();
                    if (extraWarm.Length > 0)
                    {
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var warmTasks = extraWarm.Select(h => _dnsService.ResolveIPv4Async(h, connectedBackendPort, CancellationToken.None)).ToArray();
                                await Task.WhenAll(warmTasks).ConfigureAwait(false);
                            }
                            catch
                            {
                            }
                        });
                    }
                }

                if (_settings.DiscordEnabled)
                {
                    SystemUtilities.DeployDiscordBridge(_coreDir);
                }

                if (!kernelActive && connectedEngineEnabled && !IsEngineAlive(_tunnelProcess))
                {
                    _activeStrategyName = T($"{_activeStrategyName} (حالت پروکسی)", $"{_activeStrategyName} (Proxy mode)");
                }

                SystemUtilities.EnablePacProxy(activeDomains);

                if (_settings.SoundEnabled)
                {
                    _soundPlayer.PlaySnap();
                }

                SetUiConnectedState(latency, _activeStrategyName, warningDetail);
                StartBackgroundPing();
            }
            else
            {
                _diag.SetStatus($"Failed: {failureDetail}");
                _socksRelay.BackendPort = 0;
                _socksRelay.Stop();
                await Task.Run(StopProcessesAndDriverSync);
                SetUiFailedState(failureDetail);
            }
        }
        catch (OperationCanceledException)
        {
            _diag.SetStatus("Cancelled");
            await StopTunnelAsync();
        }
        catch (Exception ex)
        {
            _diag.SetStatus($"Error: {ex.Message}");
            _socksRelay.BackendPort = 0;
            _socksRelay.Stop();
            await Task.Run(StopProcessesAndDriverSync);
            SetUiFailedState(T($"خطا: {ex.Message}", $"Error: {ex.Message}"));
        }
    }

    private string BuildTargetsLogSummary(IReadOnlyList<GameEntry> games, IReadOnlyList<GameEntry> social, int domainCount)
    {
        var parts = new List<string>();
        if (_settings.DiscordEnabled) parts.Add("Discord");
        if (games.Count > 0) parts.Add($"Games({games.Count}):{string.Join(",", games.Select(g => g.Name).Take(5))}");
        if (social.Count > 0) parts.Add($"Social({social.Count}):{string.Join(",", social.Select(s => s.Name).Take(6))}");
        parts.Add($"domains={domainCount}");
        return string.Join(" | ", parts);
    }

    private string BuildDiagnosticLogText() =>
        _diag.BuildReport(_dnsService, _socksRelay, _kernelShield, _settings.ProxyConfigs.Count);

    private async Task<TargetVerificationSummary> VerifyActiveTargetsAsync(
        IReadOnlyList<GameEntry> selectedGames,
        IReadOnlyList<GameEntry> selectedSocial,
        CancellationToken token)
    {
        Task<(bool Success, long LatencyMs, string Detail)>? discordTask = _settings.DiscordEnabled
            ? _verifier.VerifyDiscordAsync(2, token)
            : null;

        var gameChecks = new List<(GameEntry Game, Task<(bool Success, long LatencyMs, string Detail)> Task)>();
        foreach (var game in selectedGames)
        {
            if (game.Domains == null || game.Domains.Count == 0)
            {
                continue;
            }

            gameChecks.Add((game, _verifier.VerifyGameDomainsAsync(game.Domains, 2, token)));
        }

        var socialChecks = new List<(GameEntry App, Task<(bool Success, long LatencyMs, string Detail)> Task)>();
        foreach (var social in selectedSocial)
        {
            if (social.Domains == null || social.Domains.Count == 0)
            {
                continue;
            }

            socialChecks.Add((social, _verifier.VerifySocialAppAsync(social, token)));
        }

        var pending = new List<Task>();
        if (discordTask != null) pending.Add(discordTask);
        foreach (var item in gameChecks)
        {
            pending.Add(item.Task);
        }
        foreach (var item in socialChecks)
        {
            pending.Add(item.Task);
        }

        if (pending.Count == 0)
        {
            return new TargetVerificationSummary(false, 0, 0, 0, 0, T("هیچ مقصدی برای بررسی انتخاب نشده است.", "No targets selected for verification."), Array.Empty<string>());
        }

        await Task.WhenAll(pending).ConfigureAwait(false);

        int totalCount = 0;
        int passedCount = 0;
        int score = 0;
        long latencySum = 0;
        int latencyCount = 0;
        long preferredLatency = 0;
        string firstFailureDetail = string.Empty;
        var failedTargets = new List<string>();

        if (discordTask != null)
        {
            totalCount++;
            var res = discordTask.Result;
            if (res.Success)
            {
                passedCount++;
                score += 13;
                if (res.LatencyMs > 0)
                {
                    preferredLatency = res.LatencyMs;
                    latencySum += res.LatencyMs;
                    latencyCount++;
                }
            }
            else
            {
                failedTargets.Add("Discord");
                firstFailureDetail = res.Detail;
            }
        }

        foreach (var item in gameChecks)
        {
            totalCount++;
            var res = item.Task.Result;
            string gameLabel = string.IsNullOrWhiteSpace(item.Game.Name) ? "Game" : item.Game.Name;
            if (res.Success)
            {
                passedCount++;
                score += 12;
                if (res.LatencyMs > 0)
                {
                    if (preferredLatency <= 0) preferredLatency = res.LatencyMs;
                    latencySum += res.LatencyMs;
                    latencyCount++;
                }
            }
            else
            {
                failedTargets.Add(gameLabel);
                if (string.IsNullOrEmpty(firstFailureDetail))
                {
                    firstFailureDetail = res.Detail;
                }
            }
        }

        foreach (var item in socialChecks)
        {
            totalCount++;
            var res = item.Task.Result;
            if (res.Success)
            {
                passedCount++;
                score += 10;
                if (res.LatencyMs > 0)
                {
                    latencySum += res.LatencyMs;
                    latencyCount++;
                }
            }
            else
            {
                failedTargets.Add(item.App.Name);
                if (string.IsNullOrEmpty(firstFailureDetail))
                {
                    firstFailureDetail = res.Detail;
                }
            }
        }

        long resolvedLatency = preferredLatency > 0
            ? preferredLatency
            : (latencyCount > 0 ? Math.Max(1, latencySum / latencyCount) : 0);

        bool allPassed = totalCount > 0 && passedCount == totalCount;
        string detail = allPassed
            ? T("اتصال با موفقیت برقرار و تایید شد.", "Connection established and verified.")
            : (string.IsNullOrWhiteSpace(firstFailureDetail)
                ? T("اتصال به برخی مقصدهای انتخابی برقرار نشد.", "Could not reach some selected targets.")
                : firstFailureDetail);

        return new TargetVerificationSummary(allPassed, score, passedCount, totalCount, resolvedLatency, detail, failedTargets);
    }

    private string BuildFailureMessage(TargetVerificationSummary summary)
    {
        bool telegramFailed = summary.FailedTargets.Any(t => t.Contains("Telegram", StringComparison.OrdinalIgnoreCase));
        if (telegramFailed && summary.FailedTargets.Count == 1)
        {
            return T(
                "تلگرام روی این اینترنت از سمت اپراتور مسدود است. در صورت نیاز با تغییر اینترنت یا حالت پروکسی تلگرام امتحان کنید.",
                "Telegram is blocked on this ISP. Try another network or Telegram Desktop proxy (127.0.0.1:1080).");
        }

        bool spotifyArtFailed = summary.FailureDetail.Contains("artwork", StringComparison.OrdinalIgnoreCase);
        if (spotifyArtFailed)
        {
            return T(
                "سرورهای کاور و تصاویر اسپاتیفای روی این اینترنت مسدود یا با اختلال روبرو هستند.",
                "Spotify artwork CDNs are blocked or unstable on this network.");
        }

        return summary.FailureDetail;
    }

    private string BuildPartialWarningMessage(IReadOnlyList<string> failedTargets)
    {
        if (failedTargets.Count == 0)
        {
            return string.Empty;
        }

        string joined = string.Join(IsEnglish ? ", " : "، ", failedTargets.Take(3));
        string extra = failedTargets.Count > 3 ? T($" و {failedTargets.Count - 3} مورد دیگر", $" and {failedTargets.Count - 3} more") : string.Empty;
        return IsEnglish
            ? $"Connected with warnings \u2022 Unreachable: {joined}{extra}"
            : $"متصل با هشدار \u2022 عدم دسترسی روی این اینترنت: \u2066{joined}\u2069{extra}";
    }

    private async Task StopTunnelAsync()
    {
        StopBackgroundPing();
        CancelConnection();

        _socksRelay.BackendPort = 0;
        _socksRelay.Stop();

        await Task.Run(() =>
        {
            StopProcessesAndDriverSync();
            SystemUtilities.DisablePacProxy();
            SystemUtilities.CleanupDiscordBridge();
            SystemUtilities.FlushDnsCache();
        });

        _isConnected = false;
        _dnsRedirectEndpoint = null;
        SetUiIdleState();
    }

    private async Task EnsureRelayListeningAsync(CancellationToken token)
    {
        try
        {
            _socksRelay.Start();
        }
        catch (InvalidOperationException)
        {
        }

        if (_socksRelay.IsListening)
        {
            return;
        }

        await Task.Delay(150, token);
        _socksRelay.Start();

        if (!_socksRelay.IsListening)
        {
            throw new InvalidOperationException("Local SOCKS5 relay failed to listen on port 1080.");
        }
    }

    private static List<BypassStrategy> BuildOrderedStrategies(string lastWorkingName)
    {
        var list = new List<BypassStrategy>(BypassCatalog.IranStrategies.Count);
        if (!string.IsNullOrWhiteSpace(lastWorkingName))
        {
            var preferred = BypassCatalog.IranStrategies.FirstOrDefault(
                s => string.Equals(s.Name, lastWorkingName, StringComparison.OrdinalIgnoreCase));
            if (preferred != null)
            {
                list.Add(preferred);
            }
        }

        foreach (var strategy in BypassCatalog.IranStrategies)
        {
            if (!list.Contains(strategy))
            {
                list.Add(strategy);
            }
        }

        return list;
    }

    private void LaunchProxyOnly(BypassStrategy strategy, int backendPort)
    {
        _proxyProcess = null;
        _tunnelProcess = null;
        _tunnelLayerBlocked = false;

        string proxyArgs = $"-i 127.0.0.1 -p {backendPort} {strategy.ProxyArguments}".Trim();
        if (File.Exists(_proxyPath))
        {
            try
            {
                _proxyProcess = Process.Start(CreateHiddenStartInfo(_proxyPath, proxyArgs));
            }
            catch
            {
            }
        }
    }

    private static async Task WaitForPortAsync(int port, int maxWaitMs, CancellationToken token)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < maxWaitMs)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var probe = new System.Net.Sockets.TcpClient();
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                attemptCts.CancelAfter(80);
                await probe.ConnectAsync(System.Net.IPAddress.Loopback, port, attemptCts.Token).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                await Task.Delay(35, token).ConfigureAwait(false);
            }
        }
    }

    private void LaunchEngines(BypassStrategy strategy, int backendPort, string adaptedEngineArgs)
    {
        _proxyProcess = null;
        _tunnelProcess = null;
        _tunnelLayerBlocked = false;

        string proxyArgs = $"-i 127.0.0.1 -p {backendPort} {strategy.ProxyArguments}".Trim();
        if (File.Exists(_proxyPath))
        {
            try
            {
                _proxyProcess = Process.Start(CreateHiddenStartInfo(_proxyPath, proxyArgs));
            }
            catch
            {
            }
        }

        if (!string.IsNullOrWhiteSpace(adaptedEngineArgs) && File.Exists(_enginePath))
        {
            try
            {
                var tunnel = Process.Start(CreateHiddenStartInfo(_enginePath, adaptedEngineArgs, redirectOutput: true));
                if (tunnel != null)
                {
                    tunnel.OutputDataReceived += OnTunnelOutputReceived;
                    tunnel.ErrorDataReceived += OnTunnelOutputReceived;
                    tunnel.BeginOutputReadLine();
                    tunnel.BeginErrorReadLine();
                }
                _tunnelProcess = tunnel;
            }
            catch
            {
            }
        }
    }

    private void OnTunnelOutputReceived(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Data))
        {
            return;
        }

        if (e.Data.Contains("Error opening filter", StringComparison.OrdinalIgnoreCase)
            || e.Data.Contains("FWP_E_IN_USE", StringComparison.OrdinalIgnoreCase)
            || e.Data.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
        {
            _tunnelLayerBlocked = true;
        }
    }

    private ProcessStartInfo CreateHiddenStartInfo(string fileName, string arguments, bool redirectOutput = false) => new()
    {
        FileName = fileName,
        Arguments = arguments,
        WorkingDirectory = _coreDir,
        CreateNoWindow = true,
        UseShellExecute = false,
        RedirectStandardOutput = redirectOutput,
        RedirectStandardError = redirectOutput,
        WindowStyle = ProcessWindowStyle.Hidden
    };

    private static bool IsEngineAlive(Process? process)
    {
        try
        {
            return process != null && !process.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private void AttachEngineExitWatcher(Process process)
    {
        try
        {
            process.EnableRaisingEvents = true;
            process.Exited += (s, e) => Dispatcher.BeginInvoke(() => OnEngineExited(s));
        }
        catch
        {
        }
    }

    private void AttachTunnelDriverExitWatcher(Process process)
    {
        try
        {
            process.EnableRaisingEvents = true;
            process.Exited += (sender, _) => Dispatcher.BeginInvoke(() =>
            {
                if (_isConnected && ReferenceEquals(Volatile.Read(ref _tunnelProcess), sender))
                {
                    var exited = Interlocked.CompareExchange(ref _tunnelProcess, null, process);
                    exited?.Dispose();
                    if (_dnsRedirectEndpoint != null && _udpDesync.IsActive && !_udpDesync.DnsRedirectActive)
                    {
                        _udpDesync.EnableDnsRedirect(_dnsRedirectEndpoint);
                    }
                }
            });
        }
        catch
        {
        }
    }

    private async void OnEngineExited(object? sender)
    {
        if (_isConnected && ReferenceEquals(Volatile.Read(ref _proxyProcess), sender))
        {
            try
            {
                await StopTunnelAsync();
            }
            catch
            {
            }

            SetUiFailedState(T("موتور دورزدن فیلترینگ غیرمنتظره متوقف شد.", "Bypass engine stopped unexpectedly."));
        }
    }

    private async Task StartCustomProxyTunnelAsync(
        IReadOnlyList<GameEntry> selectedGames,
        IReadOnlyList<GameEntry> selectedSocial,
        CancellationToken token)
    {
        try
        {
            var candidates = BuildOrderedProxyCandidates();
            if (candidates.Count == 0)
            {
                SetUiFailedState(T(
                    "هیچ کانفیگی اضافه نشده است. از تب «کانفیگ‌ها» حداقل یک کانفیگ وارد کنید.",
                    "No configs added. Import at least one config in the Configs tab."));
                return;
            }

            var activeDomains = await Task.Run(() =>
            {
                _socksRelay.BackendPort = 0;
                StopProcessesAndDriverSync();
                _socksRelay.Stop();
                _dnsService.ClearCache();
                SystemUtilities.CleanupLegacyArtifacts();

                var domains = DomainListBuilder.BuildActiveDomains(_discordListPath, _settings.DiscordEnabled, selectedGames, selectedSocial);
                if (_settings.DiscordEnabled)
                {
                    SystemUtilities.DeployDiscordBridge(_coreDir);
                }
                else
                {
                    SystemUtilities.CleanupDiscordBridge();
                }
                Thread.Sleep(150);
                SystemUtilities.FlushDnsCache();
                return domains;
            }, token);

            token.ThrowIfCancellationRequested();

            try
            {
                await EnsureRelayListeningAsync(token);
            }
            catch (InvalidOperationException)
            {
                SetUiFailedState(T("پورت محلی 1080 توسط برنامه دیگری اشغال است.", "Local port 1080 is already in use."));
                return;
            }

            _diag.BeginSession("0.4.0", "Custom Config", $"autoSwitch={_settings.ProxyAutoSwitch} candidates={candidates.Count}", BuildTargetsLogSummary(selectedGames, selectedSocial, activeDomains.Count));

            string lastError = T("اتصال با هیچ‌کدام از کانفیگ‌ها برقرار نشد.", "Could not connect using the configured proxy.");
            ProxyConfigEntry? connectedEntry = null;
            long latency = 0;
            bool usesXray = false;

            foreach (var entry in candidates)
            {
                token.ThrowIfCancellationRequested();
                SetUiConnectingState(entry.Name);
                var stepSw = Stopwatch.StartNew();

                _customProxy.Stop();
                _socksRelay.BackendPort = 0;

                if (!ProxyUriParser.TryParse(entry.UriOrJson, out var parsed, out string parseErr) || parsed == null)
                {
                    stepSw.Stop();
                    _diag.RecordAttempt(entry.Name, entry.ProtocolLabel, stepSw.ElapsedMilliseconds, false, parseErr);
                    lastError = $"{entry.Name}: {parseErr}";
                    _configTestResults[entry.Id] = (false, parseErr);
                    continue;
                }

                bool entryUsesXray = parsed.Kind == ProxyTransportKind.Xray;
                if (entryUsesXray)
                {
                    int xrayPort = SocksRelayService.ReserveFreeLoopbackPort();
                    var (ok, err) = await _customProxy.StartAsync(_coreDir, parsed, xrayPort, token);
                    if (!ok)
                    {
                        stepSw.Stop();
                        _diag.RecordAttempt(entry.Name, parsed.ProtocolLabel, stepSw.ElapsedMilliseconds, false, err);
                        lastError = $"{entry.Name}: {err}";
                        _configTestResults[entry.Id] = (false, err);
                        continue;
                    }
                    _socksRelay.ConfigureUpstream(SocksRelayService.UpstreamMode.CustomSocks5, "127.0.0.1", xrayPort);
                }
                else if (parsed.Kind == ProxyTransportKind.Socks5)
                {
                    _socksRelay.ConfigureUpstream(SocksRelayService.UpstreamMode.CustomSocks5, parsed.Host, parsed.Port, parsed.Username, parsed.Password);
                }
                else
                {
                    _socksRelay.ConfigureUpstream(SocksRelayService.UpstreamMode.CustomHttp, parsed.Host, parsed.Port, parsed.Username, parsed.Password);
                }

                bool hasVerifyTargets = _settings.DiscordEnabled
                    || selectedGames.Any(g => g.Domains != null && g.Domains.Count > 0)
                    || selectedSocial.Any(s => s.Domains != null && s.Domains.Count > 0);
                bool verOk;
                long verLatency;
                string verErr;
                if (hasVerifyTargets)
                {
                    var sum = await VerifyActiveTargetsAsync(selectedGames, selectedSocial, token);
                    verOk = sum.PassedCount > 0;
                    verLatency = sum.LatencyMs;
                    verErr = sum.FailureDetail;
                }
                else
                {
                    (verOk, verLatency, verErr) = await _verifier.VerifyDiscordAsync(2, token);
                }
                stepSw.Stop();
                _diag.RecordAttempt(entry.Name, parsed.ProtocolLabel, stepSw.ElapsedMilliseconds, verOk, verOk ? $"{verLatency}ms" : verErr);
                if (verOk)
                {
                    connectedEntry = entry;
                    latency = Math.Max(1, verLatency);
                    usesXray = entryUsesXray;
                    _configTestResults[entry.Id] = (true, $"{latency} ms");
                    break;
                }

                lastError = $"{entry.Name}: {verErr}";
                _configTestResults[entry.Id] = (false, verErr);
                _customProxy.Stop();
                _socksRelay.BackendPort = 0;
            }

            if (connectedEntry != null)
            {
                _isConnected = true;
                _settings.ActiveProxyId = connectedEntry.Id;
                _activeStrategyName = connectedEntry.Name;
                _diag.SetStatus($"Connected ({latency}ms)", connectedEntry.Name);
                SettingsStore.SaveSettings(_settings);
                _ = usesXray;
                SystemUtilities.EnablePacProxy(activeDomains);

                if (_settings.SoundEnabled)
                {
                    _soundPlayer.PlaySnap();
                }

                SetUiConnectedState(latency, connectedEntry.Name, null);
                RefreshConfigsList();
                StartBackgroundPing();
            }
            else
            {
                _customProxy.Stop();
                _socksRelay.BackendPort = 0;
                _socksRelay.Stop();
                await Task.Run(StopProcessesAndDriverSync);
                RefreshConfigsList();
                SetUiFailedState(_settings.ProxyAutoSwitch && candidates.Count > 1
                    ? T($"همه {candidates.Count} کانفیگ ناموفق بودند. ({lastError})", $"All {candidates.Count} configs failed. ({lastError})")
                    : lastError);
            }
        }
        catch (OperationCanceledException)
        {
            await StopTunnelAsync();
        }
        catch (Exception ex)
        {
            _customProxy.Stop();
            _socksRelay.BackendPort = 0;
            _socksRelay.Stop();
            await Task.Run(StopProcessesAndDriverSync);
            SetUiFailedState(T($"خطا: {ex.Message}", $"Error: {ex.Message}"));
        }
    }

    private void StopProcessesAndDriverSync()
    {
        _customProxy.Stop();
        _smartTunnelProxy.Stop();
        _socksRelay.SecondaryTunnelPort = 0;
        _socksRelay.ClearTunnelFailoverHosts();
        _udpDesync.Stop();
        _kernelShield.Stop();
        StopProcess(ref _proxyProcess);
        StopProcess(ref _tunnelProcess);

        SystemUtilities.TerminateEngineProcesses();
        SystemUtilities.StopDriverService();
    }

    private static void StopProcess(ref Process? process)
    {
        var target = Interlocked.Exchange(ref process, null);
        if (target == null)
        {
            return;
        }

        try
        {
            target.EnableRaisingEvents = false;
            if (!target.HasExited)
            {
                target.Kill();
                target.WaitForExit(300);
            }
        }
        catch
        {
        }
        finally
        {
            target.Dispose();
        }
    }

    private void StartBackgroundPing()
    {
        _pingCts?.Cancel();
        _pingCts?.Dispose();
        _pingCts = new CancellationTokenSource();
        var token = _pingCts.Token;

        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(15000, token).ConfigureAwait(false);
                    if (!_isConnected)
                    {
                        continue;
                    }

                    long latency = 0;
                    if (_settings.DiscordEnabled)
                    {
                        SystemUtilities.DeployDiscordBridge(_coreDir);
                        latency = await _verifier.PingDiscordAsync(token).ConfigureAwait(false);
                    }
                    else
                    {
                        var gameDomain = _games
                            .Where(g => _settings.SelectedGameIds.Contains(g.Id, StringComparer.OrdinalIgnoreCase))
                            .SelectMany(g => g.Domains ?? new List<string>())
                            .FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));

                        if (!string.IsNullOrWhiteSpace(gameDomain))
                        {
                            latency = await _verifier.PingGameDomainAsync(gameDomain, token).ConfigureAwait(false);
                        }
                        else
                        {
                            var socialDomain = _socialApps
                                .Where(s => _settings.SelectedSocialIds.Contains(s.Id, StringComparer.OrdinalIgnoreCase))
                                .SelectMany(s => s.Domains ?? new List<string>())
                                .FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));

                            if (!string.IsNullOrWhiteSpace(socialDomain))
                            {
                                latency = await _verifier.PingGameDomainAsync(socialDomain, token).ConfigureAwait(false);
                            }
                        }
                    }

                    if (latency > 0)
                    {
                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            if (_isConnected)
                            {
                                UpdatePingBadge(latency);
                            }
                        });
                    }

                    if (_isConnected && _smartTunnelProxy.IsRunning && _socksRelay.SecondaryTunnelPort > 0)
                    {
                        int secPort = _socksRelay.SecondaryTunnelPort;
                        long tgProbe = await TelegramMtprotoProbe.ProbeAnyDcViaSocks5Async(secPort, 3000, token).ConfigureAwait(false);
                        bool tunnelOk = tgProbe > 0;
                        if (_smartTunnelStall.RecordProbeResult(tunnelOk) &&
                            Interlocked.CompareExchange(ref _rotatingSmartTunnel, 1, 0) == 0)
                        {
                            try
                            {
                                _settings.RouteBookByIsp ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                var book = WarpRouteBook.FromJson(_settings.RouteBookByIsp.TryGetValue(_activeIspProfile.Id, out string? bJson) ? bJson : null);
                                if (_settings.WarpEndpointsByIsp != null &&
                                    _settings.WarpEndpointsByIsp.TryGetValue(_activeIspProfile.Id, out string? curEp) &&
                                    !string.IsNullOrWhiteSpace(curEp))
                                {
                                    book.RecordFailure(curEp, _activeIspProfile.PreferredDisguises[0]);
                                    _settings.RouteBookByIsp[_activeIspProfile.Id] = book.ToJson();
                                }
                                _smartTunnelProxy.Stop();
                                int? bootstrap = _socksRelay.BackendPort > 0 ? _socksRelay.ListenPort : null;
                                var (rOk, rPort, _, _, _) = await SmartTunnelService.StartSmartTunnelAsync(
                                    _coreDir,
                                    _settings,
                                    _activeIspProfile,
                                    bootstrap,
                                    _smartTunnelProxy,
                                    token).ConfigureAwait(false);
                                if (rOk && _isConnected)
                                {
                                    _socksRelay.SecondaryTunnelPort = rPort;
                                    SettingsStore.SaveSettings(_settings);
                                }
                                _smartTunnelStall.Reset();
                            }
                            finally
                            {
                                Interlocked.Exchange(ref _rotatingSmartTunnel, 0);
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                }
            }
        }, token);
    }

    private void StopBackgroundPing()
    {
        try
        {
            _pingCts?.Cancel();
        }
        catch
        {
        }
        _pingCts?.Dispose();
        _pingCts = null;
    }

    private void DiscordToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        _settings.DiscordEnabled = DiscordToggle.IsChecked == true;
        SettingsStore.SaveSettings(_settings);
    }

    private void GameSelectorBtn_Click(object sender, RoutedEventArgs e)
    {
        _isSocialQuickSelectMode = false;
        PopulateQuickSelect();
        QuickSelectOverlay.Visibility = Visibility.Visible;
    }

    private void SocialSelectorBtn_Click(object sender, RoutedEventArgs e)
    {
        _isSocialQuickSelectMode = true;
        PopulateQuickSelect();
        QuickSelectOverlay.Visibility = Visibility.Visible;
    }

    private async void ScanSocialBtn_Click(object sender, RoutedEventArgs e)
    {
        ScanSocialBtn.IsEnabled = false;
        ScanSocialBtn.Content = T("در حال اسکن...", "Scanning...");
        SocialScanStatusText.Text = T("در حال جستجوی برنامه‌های شبکه اجتماعی نصب‌شده روی سیستم...", "Scanning installed social apps & tools...");
        SocialScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SecondaryTextBrush");

        try
        {
            using var scanCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var scanned = await GameScannerService.ScanInstalledSocialAppsAsync(scanCts.Token);
            _socialApps = GameScannerService.MergeSocialApps(_socialApps, scanned);
            SettingsStore.SaveSocialApps(_socialApps);
            SyncSelectedSocialApps(persist: false);
            RefreshSocialList(SocialSearchBox.Text);
            if (QuickSelectOverlay.Visibility == Visibility.Visible && _isSocialQuickSelectMode)
            {
                PopulateQuickSelect();
            }

            int installedCount = _socialApps.Count(s => s.IsInstalled);
            int selectedCount = GetSelectedSocialApps().Count;
            SocialScanStatusText.Text = installedCount > 0
                ? T($"اسکن کامل شد: {installedCount} برنامه نصب‌شده شناسایی شد \u2022 {selectedCount} مورد انتخاب‌شده برای اتصال همزمان.", $"Scan complete: {installedCount} installed app(s) found \u2022 {selectedCount} selected.")
                : T($"لیست شبکه‌های اجتماعی به‌روز شد \u2022 {selectedCount} مورد برای اتصال همزمان انتخاب‌شده است.", $"Social list updated \u2022 {selectedCount} selected for multi-bypass.");
            SocialScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "StatusOkBrush");
        }
        catch
        {
            SocialScanStatusText.Text = T("در اسکن برنامه‌ها خطایی رخ داد. می‌توانید فایل برنامه را بکشید یا دستی اضافه کنید.", "Scan error. You can drag & drop an app or add it manually.");
            SocialScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "StatusWarnBrush");
        }
        finally
        {
            ScanSocialBtn.IsEnabled = true;
            ScanSocialBtn.Content = T("اسکن برنامه‌ها", "Scan Apps");
        }
    }

    private async void ScanGamesBtn_Click(object sender, RoutedEventArgs e)
    {
        ScanGamesBtn.IsEnabled = false;
        ScanGamesBtn.Content = T("در حال اسکن...", "Scanning...");
        GameScanStatusText.Text = T("در حال جستجوی هوشمند بازی‌ها در درایوها، Steam، Epic، Riot و میانبرها...", "Smart-scanning drives, Steam, Epic, Riot, and shortcuts...");
        GameScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SecondaryTextBrush");

        try
        {
            var previouslyInstalled = new HashSet<string>(
                _games.Where(g => g.IsInstalled).Select(g => g.Id),
                StringComparer.OrdinalIgnoreCase);

            using var scanCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var scanned = await GameScannerService.ScanInstalledGamesAsync(scanCts.Token);
            _games = GameScannerService.MergeGames(_games, scanned);
            SettingsStore.SaveGames(_games);

            SyncSelectedGames(persist: false);
            RefreshGamesList(GameSearchBox.Text);
            PopulateQuickSelect();

            int totalInstalled = _games.Count(g => g.IsInstalled);
            int newlyFound = _games.Count(g => g.IsInstalled && !previouslyInstalled.Contains(g.Id));
            if (totalInstalled > 0)
            {
                GameScanStatusText.Text = newlyFound > 0
                    ? T($"اسکن هوشمند کامل شد: {totalInstalled} بازی نصب‌شده شناسایی شد ({newlyFound} مورد جدید).", $"Smart scan complete: {totalInstalled} installed game(s) found ({newlyFound} new).")
                    : T($"اسکن هوشمند کامل شد: {totalInstalled} بازی روی سیستم شما آماده اتصال است.", $"Smart scan complete: {totalInstalled} game(s) ready for bypass.");
                GameScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "StatusOkBrush");
            }
            else
            {
                GameScanStatusText.Text = T("بازی جدیدی پیدا نشد. میانبر یا فایل بازی را اینجا بکشید یا «+ افزودن بازی» را بزنید.", "No new games found. Drag & drop a game shortcut/executable or click '+ Add Game'.");
                GameScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SecondaryTextBrush");
            }
        }
        catch
        {
            GameScanStatusText.Text = T("در اسکن خودکار خطایی رخ داد. می‌توانید فایل بازی را به اینجا بکشید یا دستی اضافه کنید.", "Auto-scan error. You can drag & drop a game or add it manually.");
            GameScanStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "StatusWarnBrush");
        }
        finally
        {
            ScanGamesBtn.IsEnabled = true;
            ScanGamesBtn.Content = T("اسکن هوشمند", "Smart Scan");
        }
    }

    private void SetupSystemTray()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "Beshkan v0.4.0",
            Icon = LoadTrayIcon(),
            Visible = true
        };

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem(T("نمایش پنجره بشکن", "Show Beshkan"), null, (_, _) => RestoreWindow()));
        menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem(T("اتصال / قطع", "Connect / Disconnect"), null, (_, _) => Dispatcher.BeginInvoke(OnTrayToggleClicked)));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem(T("خروج کامل", "Exit"), null, (_, _) => Dispatcher.Invoke(ForceExit)));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => RestoreWindow();
    }

    private void RefreshTrayMenuLabels()
    {
        if (_trayIcon?.ContextMenuStrip is { Items.Count: >= 4 } strip)
        {
            strip.Items[0].Text = T("نمایش پنجره بشکن", "Show Beshkan");
            strip.Items[1].Text = _isConnected ? T("قطع اتصال", "Disconnect") : T("اتصال", "Connect");
            strip.Items[3].Text = T("خروج کامل", "Exit");
        }
    }

    private async void OnTrayToggleClicked()
    {
        if (_isConnected)
        {
            try
            {
                await StopTunnelAsync();
            }
            catch
            {
                SetUiFailedState(T("در قطع اتصال خطایی رخ داد.", "Failed to disconnect cleanly."));
            }
        }
        else
        {
            if (Interlocked.CompareExchange(ref _isProcessing, 1, 0) == 0)
            {
                try
                {
                    await StartTunnelAsync();
                }
                catch
                {
                    SetUiFailedState(T("در برقراری اتصال خطایی رخ داد.", "Failed to establish connection."));
                }
                finally
                {
                    Interlocked.Exchange(ref _isProcessing, 0);
                }
            }
        }
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            string localIcon = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (File.Exists(localIcon))
            {
                return new System.Drawing.Icon(localIcon, 32, 32);
            }

            using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Beshkan;component/app.ico"))?.Stream;
            if (stream != null)
            {
                return new System.Drawing.Icon(stream, 32, 32);
            }
        }
        catch
        {
        }

        return System.Drawing.SystemIcons.Shield;
    }

    private void UpdateTrayState(string tooltip, string toggleLabel)
    {
        if (_trayIcon == null)
        {
            return;
        }

        _trayIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        if (_trayIcon.ContextMenuStrip is { Items.Count: > 1 } strip)
        {
            strip.Items[1].Text = toggleLabel;
        }
    }

    public void RestoreWindow()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(RestoreWindow);
            return;
        }

        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_settings.MinimizeToTray && !_shutdownComplete)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            return;
        }

        Shutdown();
    }

    public void ForceExit()
    {
        _shutdownComplete = false;
        Shutdown();
        Application.Current.Shutdown();
    }

    private void Shutdown()
    {
        if (_shutdownComplete)
        {
            return;
        }
        _shutdownComplete = true;

        _isConnected = false;
        StopBackgroundPing();
        CancelConnection();

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _socksRelay.BackendPort = 0;
        _socksRelay.Dispose();
        _dnsService.Dispose();
        StopProcessesAndDriverSync();
        SystemUtilities.DisablePacProxy();
        SystemUtilities.CleanupDiscordBridge();

        DisposeUpdater();
        _verifier.Dispose();
        _soundPlayer.Dispose();
        _udpDesync.Dispose();
        _kernelShield.Dispose();
        _customProxy.Dispose();
        _smartTunnelProxy.Dispose();
        DetachWindowHook();
    }
}
