namespace Beshkan.Services;

using System;
using System.IO;
using System.Media;
using System.Resources;
using System.Windows;

public sealed class SoundPlayerService : IDisposable
{
    private readonly object _lock = new();
    private readonly string? _customSoundPath;
    private SoundPlayer? _player;
    private Stream? _resourceStream;
    private bool _initialized;
    private bool _disposed;

    public SoundPlayerService(string? customSoundPath = null)
    {
        _customSoundPath = customSoundPath;
        lock (_lock)
        {
            EnsureLoaded();
        }
    }

    public void PlaySnap()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                EnsureLoaded();
                _player?.Play();
            }
            catch
            {
            }
        }
    }

    private void EnsureLoaded()
    {
        if (_initialized || _disposed)
        {
            return;
        }

        _initialized = true;

        try
        {
            if (!string.IsNullOrWhiteSpace(_customSoundPath))
            {
                if (File.Exists(_customSoundPath))
                {
                    _player = new SoundPlayer(_customSoundPath);
                    _player.Load();
                }
                return;
            }

            string diskPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Audio", "silky-snap.wav");
            if (File.Exists(diskPath))
            {
                _player = new SoundPlayer(diskPath);
                _player.Load();
                return;
            }

            Stream? stream = null;
            if (UriParser.IsKnownScheme("pack") && Application.Current != null)
            {
                var uri = new Uri("pack://application:,,,/Beshkan;component/Assets/Audio/silky-snap.wav", UriKind.Absolute);
                var streamInfo = Application.GetResourceStream(uri) ?? Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Audio/silky-snap.wav", UriKind.Absolute));
                stream = streamInfo?.Stream;
            }

            stream ??= new ResourceManager("Beshkan.g", typeof(SoundPlayerService).Assembly)
                .GetStream("assets/audio/silky-snap.wav");

            if (stream != null)
            {
                _resourceStream = stream;
                _player = new SoundPlayer(_resourceStream);
                _player.Load();
            }
        }
        catch
        {
            try
            {
                _player?.Dispose();
            }
            catch
            {
            }
            _player = null;

            try
            {
                _resourceStream?.Dispose();
            }
            catch
            {
            }
            _resourceStream = null;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                _player?.Dispose();
            }
            catch
            {
            }
            _player = null;

            try
            {
                _resourceStream?.Dispose();
            }
            catch
            {
            }
            _resourceStream = null;
        }
    }
}
