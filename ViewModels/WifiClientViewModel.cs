using System.ComponentModel;
using System.Runtime.CompilerServices;
using SoundSync.Network;

namespace SoundSync.ViewModels;

public sealed class WifiChannelOption
{
    public string Key { get; init; } = "stereo";
    public string DisplayName { get; init; } = "Stereo (L + R)";
}

public sealed class WifiClientViewModel : INotifyPropertyChanged
{
    public static readonly IReadOnlyList<WifiChannelOption> ChannelOptions =
    [
        new() { Key = "stereo", DisplayName = "Stereo (L + R)" },
        new() { Key = "mono", DisplayName = "Mono (Center)" },
        new() { Key = "left", DisplayName = "Left Channel" },
        new() { Key = "right", DisplayName = "Right Channel" },
        new() { Key = "surround", DisplayName = "Surround (L - R)" },
        new() { Key = "subwoofer", DisplayName = "Subwoofer (<120 Hz)" }
    ];

    private bool _suppressSend;
    private string _name;
    private double _volumePercent;
    private bool _isMuted;
    private int _delayMs;
    private string _channelMode;
    private double _bassDb;
    private double _midDb;
    private double _trebleDb;

    public Guid Id { get; }
    public string IpAddress { get; }

    public event Action<WifiClientViewModel>? ControlChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public WifiClientViewModel(WifiClientInfo info)
    {
        Id = info.Id;
        IpAddress = info.IpAddress;
        _name = info.Name;
        _volumePercent = info.VolumePercent;
        _isMuted = info.IsMuted;
        _delayMs = info.DelayMs;
        _channelMode = info.ChannelMode;
        _bassDb = info.BassDb;
        _midDb = info.MidDb;
        _trebleDb = info.TrebleDb;
    }

    public void UpdateFromClient(WifiClientInfo info)
    {
        _suppressSend = true;
        try
        {
            Name = info.Name;
            VolumePercent = info.VolumePercent;
            IsMuted = info.IsMuted;
            DelayMs = info.DelayMs;
            ChannelMode = info.ChannelMode;
            BassDb = info.BassDb;
            MidDb = info.MidDb;
            TrebleDb = info.TrebleDb;
        }
        finally
        {
            _suppressSend = false;
        }
    }

    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            OnPropertyChanged();
            NotifyChanged();
        }
    }

    public double VolumePercent
    {
        get => _volumePercent;
        set
        {
            double c = Math.Clamp(Math.Round(value), 0, 150);
            if (Math.Abs(_volumePercent - c) < 0.01) return;
            _volumePercent = c;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumeDisplay));
            NotifyChanged();
        }
    }
    public string VolumeDisplay => $"{VolumePercent:0}%";

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (_isMuted == value) return;
            _isMuted = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MuteButtonText));
            NotifyChanged();
        }
    }
    public string MuteButtonText => IsMuted ? "Muted" : "Mute";

    public int DelayMs
    {
        get => _delayMs;
        set
        {
            int c = Math.Clamp(value, 0, 500);
            if (_delayMs == c) return;
            _delayMs = c;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DelayDisplay));
            NotifyChanged();
        }
    }
    public string DelayDisplay => $"{DelayMs} ms";

    public string ChannelMode
    {
        get => _channelMode;
        set
        {
            if (_channelMode == value) return;
            _channelMode = value;
            OnPropertyChanged();
            NotifyChanged();
        }
    }

    public double BassDb
    {
        get => _bassDb;
        set
        {
            double c = Math.Clamp(Math.Round(value), -12, 12);
            if (Math.Abs(_bassDb - c) < 0.01) return;
            _bassDb = c;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BassDisplay));
            NotifyChanged();
        }
    }
    public string BassDisplay => $"{(BassDb > 0 ? "+" : "")}{BassDb:0} dB";

    public double MidDb
    {
        get => _midDb;
        set
        {
            double c = Math.Clamp(Math.Round(value), -12, 12);
            if (Math.Abs(_midDb - c) < 0.01) return;
            _midDb = c;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MidDisplay));
            NotifyChanged();
        }
    }
    public string MidDisplay => $"{(MidDb > 0 ? "+" : "")}{MidDb:0} dB";

    public double TrebleDb
    {
        get => _trebleDb;
        set
        {
            double c = Math.Clamp(Math.Round(value), -12, 12);
            if (Math.Abs(_trebleDb - c) < 0.01) return;
            _trebleDb = c;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TrebleDisplay));
            NotifyChanged();
        }
    }
    public string TrebleDisplay => $"{(TrebleDb > 0 ? "+" : "")}{TrebleDb:0} dB";

    public object ToControlPayload() => new
    {
        type = "control",
        name = Name,
        volume = VolumePercent / 100.0,
        muted = IsMuted,
        delayMs = DelayMs,
        channelMode = ChannelMode,
        bassDb = BassDb,
        midDb = MidDb,
        trebleDb = TrebleDb
    };

    private void NotifyChanged()
    {
        if (!_suppressSend) ControlChanged?.Invoke(this);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
