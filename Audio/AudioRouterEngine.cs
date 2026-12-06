using System.Collections.Concurrent;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using SoundSync.Models;
using ChannelMode = SoundSync.Models.ChannelMode;

namespace SoundSync.Audio;

/// <summary>
/// Captures system audio from a chosen WASAPI loopback endpoint and fans it out
/// in real time to any number of linked SpeakerOutputPipelines.
/// Also includes a built-in Sync Calibration Click generator.
/// </summary>
public sealed class AudioRouterEngine : IDisposable
{
    private readonly ConcurrentDictionary<string, SpeakerOutputPipeline> _outputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _captureLock = new();

    private MMDevice? _sourceDevice;
    private WasapiLoopbackCapture? _capture;
    private WasapiOut? _silentKeepAlive;
    private float[] _stereoScratch = new float[16384];

    // Sync test click generator
    private CancellationTokenSource? _testClickCts;
    private Task? _testClickTask;

    private volatile bool _isRunning;
    private volatile bool _isTestClickRunning;
    private volatile float _sourcePeakLevel;
    private int _captureSampleRate = 48000;

    public MasterDspProcessor MasterDsp { get; } = new();
    public bool IsRunning => _isRunning;
    public bool IsTestClickRunning => _isTestClickRunning;
    public string? SourceDeviceId { get; private set; }
    public float SourcePeakLevel => _isRunning ? _sourcePeakLevel : 0f;

    public event Action<string>? StatusMessage;
    public event Action<float[], int, int>? AudioChunkReady;

    public void Start(string sourceDeviceId, IEnumerable<SpeakerProfile> enabledSpeakers)
    {
        Stop();

        lock (_captureLock)
        {
            using var enumerator = new MMDeviceEnumerator();
            _sourceDevice = enumerator.GetDevice(sourceDeviceId);
            SourceDeviceId = _sourceDevice.ID;

            _capture = new WasapiLoopbackCapture(_sourceDevice);
            _captureSampleRate = _capture.WaveFormat.SampleRate;
            _capture.DataAvailable += OnCaptureDataAvailable;
            _capture.RecordingStopped += OnCaptureStopped;

            foreach (var profile in enabledSpeakers)
            {
                if (string.Equals(profile.DeviceId, SourceDeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    // Skip routing back into the exact capture device to prevent feedback/echo
                    continue;
                }

                AddOrUpdateSpeaker(profile);
            }

            _isRunning = true;
            StartSilentKeepAlive(_sourceDevice);
            _capture.StartRecording();
        }

        StatusMessage?.Invoke($"Streaming from {_sourceDevice?.FriendlyName} to {_outputs.Count} speaker(s)");
    }

    public void Stop()
    {
        StopTestClick();

        lock (_captureLock)
        {
            _isRunning = false;
            _sourcePeakLevel = 0f;

            if (_silentKeepAlive != null)
            {
                try
                {
                    _silentKeepAlive.Stop();
                    _silentKeepAlive.Dispose();
                }
                catch { }
                _silentKeepAlive = null;
            }

            if (_capture != null)
            {
                try
                {
                    _capture.DataAvailable -= OnCaptureDataAvailable;
                    _capture.RecordingStopped -= OnCaptureStopped;
                    _capture.StopRecording();
                    _capture.Dispose();
                }
                catch { }
                _capture = null;
            }

            if (_sourceDevice != null)
            {
                try { _sourceDevice.Dispose(); } catch { }
                _sourceDevice = null;
            }

            foreach (var kvp in _outputs)
            {
                kvp.Value.Dispose();
            }
            _outputs.Clear();
        }
    }

    public bool AddOrUpdateSpeaker(SpeakerProfile profile)
    {
        if (string.Equals(profile.DeviceId, SourceDeviceId, StringComparison.OrdinalIgnoreCase))
            return false;

        if (_outputs.TryGetValue(profile.DeviceId, out var existing))
        {
            existing.DelayMs = profile.DelayMs;
            existing.Volume = profile.Volume;
            existing.IsMuted = profile.IsMuted;
            existing.ChannelMode = profile.ChannelMode;
            return true;
        }

        try
        {
            var pipeline = new SpeakerOutputPipeline(profile.DeviceId, profile);
            pipeline.Start();
            _outputs[profile.DeviceId] = pipeline;
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke($"Could not open {profile.DeviceName}: {ex.Message}");
            return false;
        }
    }

    public void RemoveSpeaker(string deviceId)
    {
        if (_outputs.TryRemove(deviceId, out var pipeline))
        {
            pipeline.Dispose();
        }
    }

    public void UpdateSpeakerSettings(string deviceId, int delayMs, float volume, float pan, bool isMuted, ChannelMode channelMode)
    {
        if (_outputs.TryGetValue(deviceId, out var pipeline))
        {
            pipeline.DelayMs = delayMs;
            pipeline.Volume = volume;
            pipeline.Pan = pan;
            pipeline.IsMuted = isMuted;
            pipeline.ChannelMode = channelMode;
        }
    }

    public float GetSpeakerPeakLevel(string deviceId)
    {
        return _outputs.TryGetValue(deviceId, out var pipeline) ? pipeline.PeakLevel : 0f;
    }

    public string? GetSpeakerError(string deviceId)
    {
        return _outputs.TryGetValue(deviceId, out var pipeline) ? pipeline.LastError : null;
    }

    public string GetSpeakerHealthText(string deviceId)
    {
        if (!_outputs.TryGetValue(deviceId, out var pipeline) || !pipeline.IsRunning)
            return string.Empty;

        return $"Buffer: {pipeline.BufferedMs} ms  |  Dropouts: {pipeline.UnderrunCount}";
    }

    public void StartTestClick(IEnumerable<SpeakerProfile> activeSpeakers)
    {
        StopTestClick();

        // If routing isn't running yet, spin up pipelines for ALL checked speakers so the user can calibrate!
        if (!_isRunning)
        {
            foreach (var profile in activeSpeakers)
            {
                if (!_outputs.ContainsKey(profile.DeviceId))
                {
                    try
                    {
                        var pipeline = new SpeakerOutputPipeline(profile.DeviceId, profile);
                        pipeline.Start();
                        _outputs[profile.DeviceId] = pipeline;
                    }
                    catch (Exception ex)
                    {
                        StatusMessage?.Invoke($"Test click failed on {profile.DeviceName}: {ex.Message}");
                    }
                }
            }
        }

        _isTestClickRunning = true;
        _testClickCts = new CancellationTokenSource();
        var ct = _testClickCts.Token;

        _testClickTask = Task.Run(async () =>
        {
            const int sampleRate = 48000;
            const int chunkMs = 20;
            const int chunkFrames = sampleRate * chunkMs / 1000; // 960 frames per 20ms
            const int periodFrames = sampleRate * 650 / 1000;    // click every 650ms
            const int clickDurationFrames = sampleRate * 18 / 1000; // 18ms crisp click

            var chunk = new float[chunkFrames * 2];
            long sampleCursor = 0;

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(chunkMs));
            try
            {
                while (await timer.WaitForNextTickAsync(ct))
                {
                    for (int i = 0; i < chunkFrames; i++)
                    {
                        long posInPeriod = (sampleCursor + i) % periodFrames;
                        float s = 0f;
                        if (posInPeriod < clickDurationFrames)
                        {
                            // Sharp, clean 1000 Hz percussive click with fast exponential decay
                            float env = MathF.Exp(-posInPeriod / (sampleRate * 0.004f));
                            s = MathF.Sin(2f * MathF.PI * 1000f * posInPeriod / sampleRate) * env * 0.55f;
                        }
                        chunk[i * 2] = s;
                        chunk[i * 2 + 1] = s;
                    }

                    sampleCursor += chunkFrames;

                    foreach (var pipeline in _outputs.Values)
                    {
                        if (pipeline.IsRunning)
                        {
                            pipeline.PushAudio(chunk, chunkFrames, sampleRate);
                        }
                    }

                    AudioChunkReady?.Invoke(chunk, chunkFrames, sampleRate);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on stop
            }
        }, ct);
    }

    public void StopTestClick()
    {
        _isTestClickRunning = false;
        if (_testClickCts != null)
        {
            try { _testClickCts.Cancel(); } catch { }
            try { _testClickTask?.Wait(300); } catch { }
            _testClickCts.Dispose();
            _testClickCts = null;
            _testClickTask = null;
        }

        // If main routing isn't running, clean up temporary test pipelines
        if (!_isRunning)
        {
            foreach (var kvp in _outputs)
            {
                kvp.Value.Dispose();
            }
            _outputs.Clear();
        }
    }

    private void OnCaptureDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_isRunning || e.BytesRecorded <= 0 || _capture == null) return;

        // While sync test click is running, mute loopback feed so clicks are crystal clear
        if (_isTestClickRunning) return;

        var fmt = _capture.WaveFormat;
        int bytesPerSample = fmt.BitsPerSample / 8;
        int channels = fmt.Channels;
        int frameBytes = bytesPerSample * channels;
        if (frameBytes <= 0) return;

        int frameCount = e.BytesRecorded / frameBytes;
        if (frameCount <= 0) return;

        if (_stereoScratch.Length < frameCount * 2)
        {
            _stereoScratch = new float[frameCount * 2];
        }

        float peak = 0f;

        bool isFloat32 = fmt.BitsPerSample == 32 &&
            (fmt.Encoding == WaveFormatEncoding.IeeeFloat ||
             (fmt is WaveFormatExtensible ext && ext.SubFormat == NAudio.MediaFoundation.AudioSubtypes.MFAudioFormat_Float) ||
             fmt.Encoding == WaveFormatEncoding.Extensible);

        if (isFloat32)
        {
            for (int f = 0; f < frameCount; f++)
            {
                int byteIdx = f * frameBytes;
                float l = BitConverter.ToSingle(e.Buffer, byteIdx);
                float r = channels > 1 ? BitConverter.ToSingle(e.Buffer, byteIdx + 4) : l;

                // If capture source is 5.1/7.1 surround, fold center/surround gently into stereo
                if (channels >= 6)
                {
                    float center = BitConverter.ToSingle(e.Buffer, byteIdx + 8) * 0.707f;
                    float sl = BitConverter.ToSingle(e.Buffer, byteIdx + 16) * 0.5f;
                    float sr = BitConverter.ToSingle(e.Buffer, byteIdx + 20) * 0.5f;
                    l = Math.Clamp(l + center + sl, -1f, 1f);
                    r = Math.Clamp(r + center + sr, -1f, 1f);
                }

                _stereoScratch[f * 2] = l;
                _stereoScratch[f * 2 + 1] = r;

                float abs = MathF.Max(MathF.Abs(l), MathF.Abs(r));
                if (abs > peak) peak = abs;
            }
        }
        else if (fmt.BitsPerSample == 16)
        {
            for (int f = 0; f < frameCount; f++)
            {
                int byteIdx = f * frameBytes;
                float l = BitConverter.ToInt16(e.Buffer, byteIdx) / 32768f;
                float r = channels > 1 ? BitConverter.ToInt16(e.Buffer, byteIdx + 2) / 32768f : l;

                _stereoScratch[f * 2] = l;
                _stereoScratch[f * 2 + 1] = r;

                float abs = MathF.Max(MathF.Abs(l), MathF.Abs(r));
                if (abs > peak) peak = abs;
            }
        }
        else
        {
            return;
        }

        // Apply Master 5-band Graphic EQ, Stereo Width, and Master Gain before fan-out
        MasterDsp.ProcessInPlace(_stereoScratch, frameCount, _captureSampleRate);

        _sourcePeakLevel = peak > _sourcePeakLevel
            ? peak
            : _sourcePeakLevel * 0.80f + peak * 0.20f;

        foreach (var pipeline in _outputs.Values)
        {
            if (pipeline.IsRunning)
            {
                pipeline.PushAudio(_stereoScratch, frameCount, _captureSampleRate);
            }
        }

        AudioChunkReady?.Invoke(_stereoScratch, frameCount, _captureSampleRate);
    }

    private void StartSilentKeepAlive(MMDevice sourceDevice)
    {
        try
        {
            // Keeps Windows WASAPI loopback firing continuously even during silence/between songs
            // so speaker buffers never drain and re-prime at a different sync offset.
            _silentKeepAlive = new WasapiOut(sourceDevice, AudioClientShareMode.Shared, useEventSync: false, latency: 100);
            _silentKeepAlive.Init(new SilenceProvider(sourceDevice.AudioClient.MixFormat));
            _silentKeepAlive.Play();
        }
        catch
        {
            _silentKeepAlive = null;
        }
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null)
        {
            StatusMessage?.Invoke($"Capture stopped: {e.Exception.Message}");
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
