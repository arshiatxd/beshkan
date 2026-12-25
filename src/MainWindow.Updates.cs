namespace Beshkan;

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Beshkan.Services;

public partial class MainWindow
{
    private const string AppVersion = "0.3.1";

    private UpdateService? _updateService;
    private UpdateInfo? _pendingUpdate;
    private CancellationTokenSource? _updateCts;
    private CancellationTokenSource? _downloadCts;
    private volatile bool _updateDownloading;
    private bool _updatePrompted;
    private bool _installerLaunched;
    private int _updateModalVersion;

    private async Task CheckForUpdatesAsync(bool manual = false)
    {
        UpdateService.CleanupStaleDownloads(TimeSpan.Zero);
        _updateService ??= new UpdateService(AppVersion);
        _updateCts ??= new CancellationTokenSource();
        var token = _updateCts.Token;

        if (!manual)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
                    if (!_updateDownloading)
                    {
                        UpdateService.CleanupStaleDownloads(TimeSpan.Zero);
                    }

                    await Task.Delay(TimeSpan.FromSeconds(85), token).ConfigureAwait(false);
                    if (!_updateDownloading)
                    {
                        UpdateService.CleanupStaleDownloads(TimeSpan.FromSeconds(60));
                    }
                }
                catch (OperationCanceledException)
                {
                }
            });
        }

        try
        {
            if (!manual)
            {
                await Task.Delay(TimeSpan.FromSeconds(2.5), token);
            }

            var info = await _updateService.CheckAsync(token);
            if (info == null || _shutdownComplete)
            {
                if (manual && !_shutdownComplete)
                {
                    ShowUpdateStatusOnly(T("شما روی آخرین نسخه بشکن هستید.", "You are already on the latest version of Beshkan."));
                }
                return;
            }

            if (!manual && _updatePrompted)
            {
                return;
            }

            _pendingUpdate = info;
            _updatePrompted = true;
            ShowUpdate(info);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void ShowUpdateStatusOnly(string message)
    {
        UpdateTitleText.Text = T($"بشکن نسخه v{AppVersion}", $"Beshkan v{AppVersion}");
        UpdateBodyText.Text = message;
        UpdateNotesText.Text = string.Empty;
        UpdateNotesBorder.Visibility = Visibility.Collapsed;
        UpdateNowBtn.Visibility = Visibility.Collapsed;
        UpdateLaterBtn.IsEnabled = true;
        UpdateLaterBtn.Content = T("بستن", "Close");
        UpdateProgressHost.Visibility = Visibility.Collapsed;
        UpdateStatusText.Visibility = Visibility.Collapsed;
        AnimateShowUpdateModal();
    }

    private void ShowUpdate(UpdateInfo info)
    {
        string version = info.Version.ToString(3);
        UpdateTitleText.Text = T($"نسخه جدید بشکن (v{version}) آماده است", $"Beshkan v{version} is available");
        UpdateBodyText.Text = T(
            $"نسخه فعلی شما v{AppVersion} است. نصاب در پوشه موقت سیستم (Temp) دانلود شده، برنامه پس از نصب مجدداً باز می‌شود و فایل نصاب موقت پاک خواهد شد.",
            $"You are running v{AppVersion}. The installer downloads to your Temp folder, restarts Beshkan after updating, and removes temporary files automatically.");
        UpdateNotesText.Text = info.Notes;
        UpdateNotesBorder.Visibility = string.IsNullOrEmpty(info.Notes) ? Visibility.Collapsed : Visibility.Visible;
        UpdateNowBtn.Visibility = Visibility.Visible;
        ResetUpdateControls(T("نصب آپدیت", "Install Update"), null);
        AnimateShowUpdateModal();

        if (!IsVisible)
        {
            _trayIcon?.ShowBalloonTip(2500, "Beshkan", T($"نسخه جدید v{version} برای بشکن منتشر شد.", $"Beshkan v{version} is now available."), System.Windows.Forms.ToolTipIcon.Info);
        }
    }

    private void AnimateShowUpdateModal()
    {
        _updateModalVersion++;
        UpdateModal.Visibility = Visibility.Visible;
        UpdateModal.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
        UpdateModalScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
        UpdateModalScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
    }

    private void HideUpdate()
    {
        int version = ++_updateModalVersion;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) =>
        {
            if (version == _updateModalVersion)
            {
                UpdateModal.Visibility = Visibility.Collapsed;
            }
        };

        UpdateModal.BeginAnimation(OpacityProperty, fade);
        UpdateModalScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, TimeSpan.FromMilliseconds(140)));
        UpdateModalScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, TimeSpan.FromMilliseconds(140)));
    }

    private void ResetUpdateControls(string primaryLabel, string? status)
    {
        UpdateNowBtn.IsEnabled = true;
        UpdateNowBtn.Content = primaryLabel;
        UpdateLaterBtn.IsEnabled = true;
        UpdateLaterBtn.Content = T("بعداً", "Later");
        UpdateProgressHost.Visibility = Visibility.Collapsed;
        UpdateProgressFill.Width = 0;
        UpdateStatusText.Text = status ?? string.Empty;
        UpdateStatusText.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void CheckUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateBtn.IsEnabled = false;
        CheckUpdateBtn.Content = T("در حال بررسی...", "Checking...");
        try
        {
            await CheckForUpdatesAsync(manual: true);
        }
        finally
        {
            CheckUpdateBtn.IsEnabled = true;
            CheckUpdateBtn.Content = T("بررسی آپدیت", "Check Updates");
        }
    }

    private async void UpdateNowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_updateDownloading || _pendingUpdate == null || _updateService == null || _updateCts == null)
        {
            return;
        }

        _updateDownloading = true;
        UpdateNowBtn.IsEnabled = false;
        UpdateNowBtn.Content = T("در حال دانلود...", "Downloading...");
        UpdateLaterBtn.Content = T("لغو", "Cancel");
        UpdateProgressFill.Width = 0;
        UpdateProgressHost.Visibility = Visibility.Visible;
        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Text = T("در حال دانلود فایل نصاب در پوشه Temp...", "Downloading installer to Temp folder...");

        var progress = new Progress<double>(fraction =>
        {
            UpdateProgressFill.Width = Math.Max(0, UpdateProgressHost.ActualWidth * fraction);
            UpdateStatusText.Text = T($"در حال دانلود نصاب... {fraction:P0}", $"Downloading installer... {fraction:P0}");
        });

        string? installerPath = null;
        var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(_updateCts.Token);
        _downloadCts = downloadCts;

        try
        {
            installerPath = await _updateService.DownloadAsync(_pendingUpdate, progress, downloadCts.Token);
        }
        catch (OperationCanceledException)
        {
            if (!_shutdownComplete)
            {
                ResetUpdateControls(T("نصب آپدیت", "Install Update"), T("دانلود لغو شد و فایل موقت پاک گردید.", "Download canceled and temp file deleted."));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            if (!_shutdownComplete)
            {
                ResetUpdateControls(T("تلاش مجدد", "Retry"), T($"خطا در دانلود: {ex.Message}", $"Download error: {ex.Message}"));
            }
        }
        finally
        {
            _updateDownloading = false;
            if (ReferenceEquals(_downloadCts, downloadCts))
            {
                _downloadCts = null;
            }
            downloadCts.Dispose();
        }

        if (installerPath != null && !_shutdownComplete)
        {
            LaunchInstaller(installerPath);
        }
    }

    private void UpdateLaterBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_updateDownloading)
        {
            try
            {
                _downloadCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            return;
        }

        HideUpdate();
    }

    private void LaunchInstaller(string installerPath)
    {
        UpdateNowBtn.IsEnabled = false;
        UpdateLaterBtn.IsEnabled = false;
        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Text = T("در حال اجرای نصاب و به‌روزرسانی...", "Launching installer...");

        try
        {
            var startInfo = new ProcessStartInfo(installerPath)
            {
                UseShellExecute = true,
                Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
                WorkingDirectory = Path.GetDirectoryName(installerPath) ?? UpdateService.DownloadDirectory
            };

            if (Process.Start(startInfo) == null)
            {
                throw new InvalidOperationException(T("فایل نصاب اجرا نشد.", "Installer process could not be started."));
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            UpdateService.TryDeleteFile(installerPath);
            ResetUpdateControls(T("تلاش مجدد", "Retry"), T($"خطا در اجرای نصاب: {ex.Message}", $"Installer launch error: {ex.Message}"));
            return;
        }

        _installerLaunched = true;
        ForceExit();
    }

    private void DisposeUpdater()
    {
        try
        {
            _downloadCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            _updateCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _updateCts?.Dispose();
        _updateCts = null;
        _updateService?.Dispose();
        _updateService = null;

        if (!_installerLaunched)
        {
            UpdateService.CleanupStaleDownloads(TimeSpan.Zero);
        }
    }
}
