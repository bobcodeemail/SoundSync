using System.ComponentModel;
using System.Runtime.CompilerServices;
using SoundSync.Audio;
using SoundSync.Models;

namespace SoundSync.ViewModels;

public sealed class ChannelModeOption
{
    public ChannelMode Mode { get; init; }
    public string DisplayName { get; init; } = string.Empty;
}

public sealed class SpeakerViewModel : INotifyPropertyChanged
{
    public static readonly IReadOnlyList<ChannelModeOption> AvailableChannelModes =
    [
        new() { Mode = ChannelMode.Stereo, DisplayName = ChannelMode.Stereo.ToDisplayName() },
        new() { Mode = ChannelMode.Mono, DisplayName = ChannelMode.Mono.ToDisplayName() },
        new() { Mode = ChannelMode.LeftOnly, DisplayName = ChannelMode.LeftOnly.ToDisplayName() },
        new() { Mode = ChannelMode.RightOnly, DisplayName = ChannelMode.RightOnly.ToDisplayName() },
        new() { Mode = ChannelMode.SurroundAmbient, DisplayName = ChannelMode.SurroundAmbient.ToDisplayName() },
        new() { Mode = ChannelMode.Subwoofer, DisplayName = ChannelMode.Subwoofer.ToDisplayName() }
    ];

    private bool _isEnabled;
    private bool _isSourceDevice;
    private double _volumePercent = 100.0;
    private double _panPercent; // -100 (L) .. 0 (C) .. +100 (R)
    private bool _isMuted;
    private int _delayMs;
    private ChannelMode _channelMode = ChannelMode.Stereo;
    private double _peakLevel;
    private string _statusNote = string.Empty;

    public string DeviceId { get; }
    public string FriendlyName { get; }
    public bool IsBluetooth { get; }
    public bool IsHandsFree { get; }
    public bool IsDefault { get; }
    public int SampleRate { get; }
    public string BadgeText => IsHandsFree
        ? "Hands-Free (Low Quality)"
        : (IsBluetooth ? "Bluetooth" : "Wired");
    public string SampleRateText => $"{SampleRate / 1000.0:0.#} kHz";

    public event Action<SpeakerViewModel>? SettingsChanged;
    public event Action<SpeakerViewModel>? EnabledChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public SpeakerViewModel(AudioDeviceInfo device, SpeakerProfile? saved)
    {
        DeviceId = device.Id;
        FriendlyName = device.FriendlyName;
        IsBluetooth = device.IsBluetooth;
        IsHandsFree = device.IsHandsFree;
        IsDefault = device.IsDefault;
        SampleRate = device.SampleRate;

        if (saved != null)
        {
            _isEnabled = saved.IsEnabled;
            _volumePercent = Math.Clamp(saved.Volume * 100.0, 0, 150);
            _panPercent = Math.Clamp(saved.Pan * 100.0, -100, 100);
            _isMuted = saved.IsMuted;
            _delayMs = Math.Clamp(saved.DelayMs, 0, 500);
            _channelMode = saved.ChannelMode;
        }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value) return;
            _isEnabled = value;
            OnPropertyChanged();
            EnabledChanged?.Invoke(this);
        }
    }

    public bool IsSourceDevice
    {
        get => _isSourceDevice;
        set
        {
            if (_isSourceDevice == value) return;
            _isSourceDevice = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanRouteAsOutput));
        }
    }

    public bool CanRouteAsOutput => !IsSourceDevice;

    public double VolumePercent
    {
        get => _volumePercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value), 0, 150);
            if (Math.Abs(_volumePercent - clamped) < 0.01) return;
            _volumePercent = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumeDisplay));
            SettingsChanged?.Invoke(this);
        }
    }

    public string VolumeDisplay => $"{VolumePercent:0}%";

    public double PanPercent
    {
        get => _panPercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value), -100, 100);
            if (Math.Abs(_panPercent - clamped) < 0.01) return;
            _panPercent = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PanDisplay));
            SettingsChanged?.Invoke(this);
        }
    }

    public string PanDisplay => PanPercent switch
    {
        < -2 => $"L {Math.Abs(PanPercent):0}%",
        > 2 => $"R {PanPercent:0}%",
        _ => "Center"
    };

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (_isMuted == value) return;
            _isMuted = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MuteButtonText));
            SettingsChanged?.Invoke(this);
        }
    }

    public string MuteButtonText => IsMuted ? "Muted" : "Mute";

    public int DelayMs
    {
        get => _delayMs;
        set
        {
            int clamped = Math.Clamp(value, 0, 500);
            if (_delayMs == clamped) return;
            _delayMs = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DelayDisplay));
            SettingsChanged?.Invoke(this);
        }
    }

    public string DelayDisplay => $"{DelayMs} ms";

    public ChannelMode ChannelMode
    {
        get => _channelMode;
        set
        {
            if (_channelMode == value) return;
            _channelMode = value;
            OnPropertyChanged();
            SettingsChanged?.Invoke(this);
        }
    }

    public double PeakLevel
    {
        get => _peakLevel;
        set
        {
            if (Math.Abs(_peakLevel - value) < 0.005) return;
            _peakLevel = value;
            OnPropertyChanged();
        }
    }

    public string StatusNote
    {
        get => _statusNote;
        set
        {
            if (_statusNote == value) return;
            _statusNote = value;
            OnPropertyChanged();
        }
    }

    public SpeakerProfile ToProfile() => new()
    {
        DeviceId = DeviceId,
        DeviceName = FriendlyName,
        IsEnabled = IsEnabled,
        Volume = (float)(VolumePercent / 100.0),
        Pan = (float)(PanPercent / 100.0),
        IsMuted = IsMuted,
        DelayMs = DelayMs,
        ChannelMode = ChannelMode
    };

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
