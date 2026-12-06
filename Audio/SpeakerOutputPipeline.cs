using NAudio.CoreAudioApi;
using NAudio.Wave;
using SoundSync.Models;
using ChannelMode = SoundSync.Models.ChannelMode;

namespace SoundSync.Audio;

/// <summary>
/// Manages playback to a single output speaker (Bluetooth or wired) using
/// Bluetooth-friendly timer-driven WASAPI shared mode and unified PLL resampling.
/// </summary>
public sealed class SpeakerOutputPipeline : IDisposable
{
    private readonly MMDevice _device;
    private readonly WasapiOut _wasapiOut;
    private readonly DelayRingSampleProvider _delayProvider;
    private bool _disposed;

    public string DeviceId { get; }
    public string DeviceName { get; }
    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public int DelayMs
    {
        get => _delayProvider.DelayMs;
        set => _delayProvider.DelayMs = value;
    }

    public float Volume
    {
        get => _delayProvider.Volume;
        set => _delayProvider.Volume = value;
    }

    public float Pan
    {
        get => _delayProvider.Pan;
        set => _delayProvider.Pan = value;
    }

    public bool IsMuted
    {
        get => _delayProvider.IsMuted;
        set => _delayProvider.IsMuted = value;
    }

    public ChannelMode ChannelMode
    {
        get => _delayProvider.ChannelMode;
        set => _delayProvider.ChannelMode = value;
    }

    public float PeakLevel => IsRunning ? _delayProvider.PeakLevel : 0f;
    public int BufferedMs => IsRunning ? _delayProvider.BufferedMs : 0;
    public int UnderrunCount => IsRunning ? _delayProvider.UnderrunCount : 0;

    public SpeakerOutputPipeline(string deviceId, SpeakerProfile initialProfile)
    {
        DeviceId = deviceId;
        using var enumerator = new MMDeviceEnumerator();
        _device = enumerator.GetDevice(deviceId);
        DeviceName = _device.FriendlyName;

        int targetSampleRate = _device.AudioClient.MixFormat.SampleRate;
        _delayProvider = new DelayRingSampleProvider(targetSampleRate)
        {
            DelayMs = initialProfile.DelayMs,
            Volume = initialProfile.Volume,
            Pan = initialProfile.Pan,
            IsMuted = initialProfile.IsMuted,
            ChannelMode = initialProfile.ChannelMode
        };

        // Shared mode, timer-driven (useEventSync: false), 60ms WASAPI buffer:
        // Pulls ~30ms chunks from our 200ms ring buffer so reads can never drain the buffer.
        _wasapiOut = new WasapiOut(_device, AudioClientShareMode.Shared, useEventSync: false, latency: 60);
        _wasapiOut.PlaybackStopped += OnPlaybackStopped;
        _wasapiOut.Init(_delayProvider);
    }

    public void Start()
    {
        if (_disposed || IsRunning) return;
        try
        {
            _delayProvider.Clear();
            _wasapiOut.Play();
            IsRunning = true;
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            IsRunning = false;
            throw;
        }
    }

    public void PushAudio(float[] stereoInterleaved, int frameCount, int sourceSampleRate)
    {
        if (_disposed || !IsRunning || frameCount <= 0) return;
        _delayProvider.WriteStereoFrames(stereoInterleaved, frameCount, sourceSampleRate);
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        IsRunning = false;
        if (e.Exception != null)
        {
            LastError = e.Exception.Message;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsRunning = false;

        try
        {
            _wasapiOut.PlaybackStopped -= OnPlaybackStopped;
            _wasapiOut.Stop();
            _wasapiOut.Dispose();
        }
        catch { }

        try
        {
            _device.Dispose();
        }
        catch { }
    }
}
