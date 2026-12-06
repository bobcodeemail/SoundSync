using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using SoundSync.Audio;
using SoundSync.Models;
using SoundSync.Network;

namespace SoundSync.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AudioRouterEngine _engine = new();
    private readonly WifiAudioServer _wifiServer = new();
    private readonly DispatcherTimer _meterTimer;
    private AppSettings _settings;

    private AudioDeviceInfo? _selectedSource;
    private bool _isRouting;
    private bool _isTestClickActive;
    private bool _isWifiServerRunning;
    private string _wifiUrl = "Not running — click Start Wi-Fi Server";
    private int _wifiClientCount;
    private double _sourcePeakLevel;
    private string _statusText = "Ready — link local speakers or start the Wi-Fi Server for phones/tablets.";

    // Master EQ & Spatial Sound Controls
    private bool _eqEnabled = true;
    private double _eq60Hz;
    private double _eq230Hz;
    private double _eq910Hz;
    private double _eq3600Hz;
    private double _eq12000Hz;
    private double _stereoWidthPercent = 100.0;
    private double _masterVolumePercent = 100.0;

    public ObservableCollection<AudioDeviceInfo> SourceDevices { get; } = [];
    public ObservableCollection<SpeakerViewModel> Speakers { get; } = [];
    public ObservableCollection<WifiClientViewModel> WifiClients { get; } = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel()
    {
        _settings = SettingsManager.Load();
        LoadMasterEqFromSettings();

        _engine.StatusMessage += msg =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => StatusText = msg);
        };
        _engine.AudioChunkReady += (samples, frames, rate) =>
        {
            _wifiServer.BroadcastStereoFloat(samples, frames, rate);
        };

        _wifiServer.ClientConnected += info =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                var vm = new WifiClientViewModel(info);
                vm.ControlChanged += OnWifiClientControlChanged;
                WifiClients.Add(vm);
                OnPropertyChanged(nameof(HasWifiClients));
            });
        };
        _wifiServer.ClientStateUpdated += info =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                var existing = WifiClients.FirstOrDefault(c => c.Id == info.Id);
                existing?.UpdateFromClient(info);
            });
        };
        _wifiServer.ClientDisconnected += id =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                var existing = WifiClients.FirstOrDefault(c => c.Id == id);
                if (existing != null)
                {
                    existing.ControlChanged -= OnWifiClientControlChanged;
                    WifiClients.Remove(existing);
                    OnPropertyChanged(nameof(HasWifiClients));
                }
            });
        };
        _wifiServer.ClientCountChanged += count =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                WifiClientCount = count;
                if (IsWifiServerRunning)
                {
                    StatusText = count > 0
                        ? $"Wi-Fi Server live at {WifiUrl} — {count} device(s) connected."
                        : $"Wi-Fi Server live at {WifiUrl} — open this link on a phone/tablet.";
                }
            });
        };
        _wifiServer.MediaCommandReceived += action =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => HandleMediaAction(action, fromWifi: true));
        };
        _wifiServer.ServerError += err =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => StatusText = $"Wi-Fi Server error: {err}");
        };

        _meterTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33) // ~30 FPS smooth meters
        };
        _meterTimer.Tick += OnMeterTick;
        _meterTimer.Start();

        RefreshDevices();
    }

    public AudioDeviceInfo? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (_selectedSource == value) return;
            _selectedSource = value;
            OnPropertyChanged();

            UpdateSourceFlags();
            SaveSettings();

            if (IsRouting && _selectedSource != null)
            {
                // Restart routing on new source automatically
                StartRouting();
            }
        }
    }

    public bool IsRouting
    {
        get => _isRouting;
        private set
        {
            if (_isRouting == value) return;
            _isRouting = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StartStopButtonText));
        }
    }

    public string StartStopButtonText => IsRouting ? "Stop Linking" : "Start Linking";

    public bool IsTestClickActive
    {
        get => _isTestClickActive;
        private set
        {
            if (_isTestClickActive == value) return;
            _isTestClickActive = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TestClickButtonText));
        }
    }

    public string TestClickButtonText => IsTestClickActive ? "Stop Sync Click" : "Sync Test Click";

    public bool IsWifiServerRunning
    {
        get => _isWifiServerRunning;
        private set
        {
            if (_isWifiServerRunning == value) return;
            _isWifiServerRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WifiServerButtonText));
        }
    }

    public string WifiServerButtonText => IsWifiServerRunning ? "Stop Wi-Fi Server" : "Start Wi-Fi Server";

    public string WifiUrl
    {
        get => _wifiUrl;
        private set
        {
            if (_wifiUrl == value) return;
            _wifiUrl = value;
            OnPropertyChanged();
        }
    }

    public int WifiClientCount
    {
        get => _wifiClientCount;
        private set
        {
            if (_wifiClientCount == value) return;
            _wifiClientCount = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WifiClientsBadgeText));
        }
    }

    public string WifiClientsBadgeText => WifiClientCount == 1
        ? "1 DEVICE CONNECTED"
        : $"{WifiClientCount} DEVICES CONNECTED";

    public bool HasWifiClients => WifiClients.Count > 0;

    // Master EQ & Spatial Controls
    public bool EqEnabled
    {
        get => _eqEnabled;
        set { if (_eqEnabled == value) return; _eqEnabled = value; OnPropertyChanged(); ApplyMasterDsp(); SaveSettings(); }
    }

    public double Eq60Hz
    {
        get => _eq60Hz;
        set { double c = Math.Clamp(Math.Round(value, 1), -12, 12); if (Math.Abs(_eq60Hz - c) < 0.05) return; _eq60Hz = c; OnPropertyChanged(); OnPropertyChanged(nameof(Eq60Display)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string Eq60Display => FormatDb(Eq60Hz);

    public double Eq230Hz
    {
        get => _eq230Hz;
        set { double c = Math.Clamp(Math.Round(value, 1), -12, 12); if (Math.Abs(_eq230Hz - c) < 0.05) return; _eq230Hz = c; OnPropertyChanged(); OnPropertyChanged(nameof(Eq230Display)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string Eq230Display => FormatDb(Eq230Hz);

    public double Eq910Hz
    {
        get => _eq910Hz;
        set { double c = Math.Clamp(Math.Round(value, 1), -12, 12); if (Math.Abs(_eq910Hz - c) < 0.05) return; _eq910Hz = c; OnPropertyChanged(); OnPropertyChanged(nameof(Eq910Display)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string Eq910Display => FormatDb(Eq910Hz);

    public double Eq3600Hz
    {
        get => _eq3600Hz;
        set { double c = Math.Clamp(Math.Round(value, 1), -12, 12); if (Math.Abs(_eq3600Hz - c) < 0.05) return; _eq3600Hz = c; OnPropertyChanged(); OnPropertyChanged(nameof(Eq3600Display)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string Eq3600Display => FormatDb(Eq3600Hz);

    public double Eq12000Hz
    {
        get => _eq12000Hz;
        set { double c = Math.Clamp(Math.Round(value, 1), -12, 12); if (Math.Abs(_eq12000Hz - c) < 0.05) return; _eq12000Hz = c; OnPropertyChanged(); OnPropertyChanged(nameof(Eq12000Display)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string Eq12000Display => FormatDb(Eq12000Hz);

    public double StereoWidthPercent
    {
        get => _stereoWidthPercent;
        set { double c = Math.Clamp(Math.Round(value), 0, 160); if (Math.Abs(_stereoWidthPercent - c) < 0.1) return; _stereoWidthPercent = c; OnPropertyChanged(); OnPropertyChanged(nameof(StereoWidthDisplay)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string StereoWidthDisplay => $"{StereoWidthPercent:0}%";

    public double MasterVolumePercent
    {
        get => _masterVolumePercent;
        set { double c = Math.Clamp(Math.Round(value), 0, 150); if (Math.Abs(_masterVolumePercent - c) < 0.1) return; _masterVolumePercent = c; OnPropertyChanged(); OnPropertyChanged(nameof(MasterVolumeDisplay)); ApplyMasterDsp(); SaveSettings(); }
    }
    public string MasterVolumeDisplay => $"{MasterVolumePercent:0}%";

    private static string FormatDb(double db) => db > 0.05 ? $"+{db:0.#} dB" : $"{db:0.#} dB";

    public void ApplyEqPreset(string preset)
    {
        EqEnabled = true;
        switch (preset)
        {
            case "Flat":
                (Eq60Hz, Eq230Hz, Eq910Hz, Eq3600Hz, Eq12000Hz, StereoWidthPercent) = (0, 0, 0, 0, 0, 100);
                break;
            case "BassBoost":
                (Eq60Hz, Eq230Hz, Eq910Hz, Eq3600Hz, Eq12000Hz, StereoWidthPercent) = (7, 4, 0, 1, 2, 105);
                break;
            case "SurroundCinema":
                (Eq60Hz, Eq230Hz, Eq910Hz, Eq3600Hz, Eq12000Hz, StereoWidthPercent) = (5, 2, -1, 3, 5, 145);
                break;
            case "VocalClarity":
                (Eq60Hz, Eq230Hz, Eq910Hz, Eq3600Hz, Eq12000Hz, StereoWidthPercent) = (-2, 0, 4, 5, 2, 100);
                break;
            case "Party":
                (Eq60Hz, Eq230Hz, Eq910Hz, Eq3600Hz, Eq12000Hz, StereoWidthPercent) = (6, 3, -1, 4, 6, 125);
                break;
        }
        StatusText = $"Applied EQ preset: {preset}";
    }

    public void PingWifiClient(Guid clientId)
    {
        _wifiServer.PingClient(clientId);
        StatusText = "Sent Identify chime to Wi-Fi speaker.";
    }

    public void DisconnectWifiClient(Guid clientId)
    {
        _wifiServer.DisconnectClient(clientId);
        StatusText = "Disconnected Wi-Fi speaker.";
    }

    public void HandleMediaAction(string action, bool fromWifi = false)
    {
        string src = fromWifi ? " (from Wi-Fi remote)" : "";
        switch (action.ToLowerInvariant())
        {
            case "prev":
                SystemMediaController.PreviousTrack();
                StatusText = $"Media: Previous track{src}.";
                break;
            case "playpause":
                SystemMediaController.PlayPause();
                StatusText = $"Media: Play / Pause{src}.";
                break;
            case "next":
                SystemMediaController.NextTrack();
                StatusText = $"Media: Next track{src}.";
                break;
        }
    }

    private void OnWifiClientControlChanged(WifiClientViewModel vm)
    {
        _wifiServer.SendControlToClient(vm.Id, vm.ToControlPayload());
    }

    private void LoadMasterEqFromSettings()
    {
        var eq = _settings.MasterEq ?? new MasterEqSettings();
        _eqEnabled = eq.Enabled;
        _eq60Hz = eq.Band60Hz;
        _eq230Hz = eq.Band230Hz;
        _eq910Hz = eq.Band910Hz;
        _eq3600Hz = eq.Band3600Hz;
        _eq12000Hz = eq.Band12000Hz;
        _stereoWidthPercent = Math.Clamp(eq.StereoWidthPercent, 0, 160);
        _masterVolumePercent = Math.Clamp(eq.MasterVolumePercent, 0, 150);
        ApplyMasterDsp();
    }

    private void ApplyMasterDsp()
    {
        _engine.MasterDsp.EqEnabled = _eqEnabled;
        _engine.MasterDsp.SetBands(_eq60Hz, _eq230Hz, _eq910Hz, _eq3600Hz, _eq12000Hz);
        _engine.MasterDsp.StereoWidth = (float)(_stereoWidthPercent / 100.0);
        _engine.MasterDsp.MasterGain = (float)(_masterVolumePercent / 100.0);
    }

    public double SourcePeakLevel
    {
        get => _sourcePeakLevel;
        private set
        {
            if (Math.Abs(_sourcePeakLevel - value) < 0.005) return;
            _sourcePeakLevel = value;
            OnPropertyChanged();
        }
    }

    public string StatusText
    {
        get => _statusText;
        set
        {
            if (_statusText == value) return;
            _statusText = value;
            OnPropertyChanged();
        }
    }

    public void RefreshDevices()
    {
        bool wasRouting = IsRouting;
        if (wasRouting)
        {
            StopRouting();
        }

        string? preferredSourceId = SelectedSource?.Id ?? _settings.LastSourceDeviceId;

        var devices = AudioDeviceDiscovery.GetActiveRenderDevices();

        SourceDevices.Clear();
        foreach (var dev in devices)
        {
            SourceDevices.Add(dev);
        }

        // Unsubscribe old VMs
        foreach (var vm in Speakers)
        {
            vm.SettingsChanged -= OnSpeakerSettingsChanged;
            vm.EnabledChanged -= OnSpeakerEnabledChanged;
        }
        Speakers.Clear();

        foreach (var dev in devices)
        {
            _settings.Speakers.TryGetValue(dev.Id, out var saved);
            var vm = new SpeakerViewModel(dev, saved);

            // First-run convenience: auto-enable Bluetooth speakers that aren't the default device
            if (saved == null && dev.IsBluetooth && !dev.IsDefault)
            {
                vm.IsEnabled = true;
            }

            vm.SettingsChanged += OnSpeakerSettingsChanged;
            vm.EnabledChanged += OnSpeakerEnabledChanged;
            Speakers.Add(vm);
        }

        // Pick source device
        SelectedSource = SourceDevices.FirstOrDefault(d => d.Id == preferredSourceId)
                         ?? SourceDevices.FirstOrDefault(d => d.IsDefault)
                         ?? SourceDevices.FirstOrDefault();

        UpdateSourceFlags();

        int btCount = devices.Count(d => d.IsBluetooth);
        StatusText = $"Found {devices.Count} audio device(s) ({btCount} Bluetooth).";

        if (wasRouting && SelectedSource != null)
        {
            StartRouting();
        }
    }

    public void ToggleRouting()
    {
        if (IsRouting)
            StopRouting();
        else
            StartRouting();
    }

    public void StartRouting()
    {
        if (SelectedSource == null)
        {
            StatusText = "No audio source device found. Connect an audio device and click Refresh.";
            return;
        }

        var enabledProfiles = Speakers
            .Where(s => s.IsEnabled && !s.IsSourceDevice)
            .Select(s => s.ToProfile())
            .ToList();

        if (enabledProfiles.Count == 0 && !IsWifiServerRunning)
        {
            StatusText = "Enable a speaker below or start the Wi-Fi Server to stream audio.";
            return;
        }

        try
        {
            _engine.Start(SelectedSource.Id, enabledProfiles);
            IsRouting = true;
            SaveSettings();
        }
        catch (Exception ex)
        {
            IsRouting = false;
            StatusText = $"Failed to start audio routing: {ex.Message}";
        }
    }

    public void StopRouting()
    {
        _engine.Stop();
        IsRouting = false;
        IsTestClickActive = false;
        SourcePeakLevel = 0;
        foreach (var spk in Speakers)
        {
            spk.PeakLevel = 0;
            spk.StatusNote = string.Empty;
        }
        StatusText = "Stopped.";
    }

    public void ToggleTestClick()
    {
        if (IsTestClickActive)
        {
            _engine.StopTestClick();
            IsTestClickActive = false;
            StatusText = IsRouting
                ? "Sync click stopped — live audio resumed."
                : "Sync click stopped.";
            return;
        }

        var targets = Speakers
            .Where(s => s.IsEnabled && (!IsRouting || !s.IsSourceDevice))
            .Select(s => s.ToProfile())
            .ToList();

        if (targets.Count == 0 && WifiClientCount == 0)
        {
            StatusText = "Enable a local speaker or connect a Wi-Fi device to run the Sync Test Click.";
            return;
        }

        _engine.StartTestClick(targets);
        IsTestClickActive = true;
        StatusText = "Playing Sync Test Click — adjust Delay (ms) on PC or phone until the clicks merge into one!";
    }

    public void ToggleWifiServer()
    {
        if (IsWifiServerRunning)
        {
            _wifiServer.Stop();
            IsWifiServerRunning = false;
            WifiUrl = "Not running — click Start Wi-Fi Server";
            WifiClientCount = 0;
            StatusText = IsRouting ? "Wi-Fi Server stopped (local linking still active)." : "Wi-Fi Server stopped.";
            return;
        }

        if (SelectedSource == null)
        {
            StatusText = "Select an Audio Source first before starting the Wi-Fi Server.";
            return;
        }

        try
        {
            _wifiServer.Start(8765);
            IsWifiServerRunning = true;
            WifiUrl = _wifiServer.LocalUrl;

            // Automatically start WASAPI loopback capture if not already running
            if (!IsRouting)
            {
                StartRouting();
            }

            StatusText = $"Wi-Fi Server live at {WifiUrl} — open this link on your phone/tablet.";
        }
        catch (Exception ex)
        {
            IsWifiServerRunning = false;
            StatusText = $"Could not start Wi-Fi Server: {ex.Message}";
        }
    }

    public void CopyWifiUrl()
    {
        if (!IsWifiServerRunning) return;
        try
        {
            System.Windows.Clipboard.SetText(WifiUrl);
            StatusText = $"Copied {WifiUrl} to clipboard!";
        }
        catch { }
    }

    private void UpdateSourceFlags()
    {
        string? sourceId = SelectedSource?.Id;
        foreach (var spk in Speakers)
        {
            spk.IsSourceDevice = string.Equals(spk.DeviceId, sourceId, StringComparison.OrdinalIgnoreCase);
            spk.StatusNote = spk.IsSourceDevice
                ? "Capture Source (playing directly from Windows)"
                : string.Empty;
        }
    }

    private void OnSpeakerSettingsChanged(SpeakerViewModel spk)
    {
        _engine.UpdateSpeakerSettings(
            spk.DeviceId,
            spk.DelayMs,
            (float)(spk.VolumePercent / 100.0),
            (float)(spk.PanPercent / 100.0),
            spk.IsMuted,
            spk.ChannelMode);

        SaveSettings();
    }

    private void OnSpeakerEnabledChanged(SpeakerViewModel spk)
    {
        if (IsRouting && !spk.IsSourceDevice)
        {
            if (spk.IsEnabled)
            {
                bool ok = _engine.AddOrUpdateSpeaker(spk.ToProfile());
                spk.StatusNote = ok ? "Linked" : "Failed to open device";
            }
            else
            {
                _engine.RemoveSpeaker(spk.DeviceId);
                spk.PeakLevel = 0;
                spk.StatusNote = string.Empty;
            }
        }

        SaveSettings();
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        if (!IsRouting && !IsTestClickActive) return;

        SourcePeakLevel = Math.Min(1.0, _engine.SourcePeakLevel * 1.15);

        foreach (var spk in Speakers)
        {
            if (spk.IsSourceDevice && IsRouting)
            {
                spk.PeakLevel = SourcePeakLevel;
                continue;
            }

            if (spk.IsEnabled)
            {
                spk.PeakLevel = Math.Min(1.0, _engine.GetSpeakerPeakLevel(spk.DeviceId) * 1.15);
                var err = _engine.GetSpeakerError(spk.DeviceId);
                if (!string.IsNullOrEmpty(err))
                {
                    spk.StatusNote = $"Error: {err}";
                }
                else
                {
                    spk.StatusNote = _engine.GetSpeakerHealthText(spk.DeviceId);
                }
            }
            else
            {
                spk.PeakLevel = 0;
            }
        }
    }

    private void SaveSettings()
    {
        _settings.LastSourceDeviceId = SelectedSource?.Id;
        _settings.MasterEq = new MasterEqSettings
        {
            Enabled = _eqEnabled,
            Band60Hz = _eq60Hz,
            Band230Hz = _eq230Hz,
            Band910Hz = _eq910Hz,
            Band3600Hz = _eq3600Hz,
            Band12000Hz = _eq12000Hz,
            StereoWidthPercent = _stereoWidthPercent,
            MasterVolumePercent = _masterVolumePercent
        };
        foreach (var spk in Speakers)
        {
            _settings.Speakers[spk.DeviceId] = spk.ToProfile();
        }
        SettingsManager.Save(_settings);
    }

    public void Dispose()
    {
        _meterTimer.Stop();
        SaveSettings();
        _wifiServer.Dispose();
        _engine.Dispose();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
