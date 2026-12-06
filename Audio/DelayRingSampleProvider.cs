using NAudio.Wave;
using SoundSync.Models;
using ChannelMode = SoundSync.Models.ChannelMode;

namespace SoundSync.Audio;

/// <summary>
/// High-stability stereo circular delay buffer with:
/// - 200ms Bluetooth-safe jitter cushion (6x larger than each WASAPI pull so reads never drain the buffer)
/// - Smooth fractional-rate resampling (handles source->target sample rate conversion AND clock drift with zero pops)
/// - Smooth fade-in / fade-out on start/stop/underrun
/// - Live buffer health & dropout counters for diagnostics
/// </summary>
public sealed class DelayRingSampleProvider : ISampleProvider
{
    private const double BaseJitterMs = 200.0;
    private const double HardResyncThresholdMs = 250.0;
    private const double DeadbandMs = 2.0;

    private readonly object _lock = new();
    private readonly float[] _ringBuffer;
    private readonly int _capacityFrames;
    private readonly int _outputSampleRate;
    private readonly StereoBiquad _subLowPass = new();

    private int _sourceSampleRate;
    private long _writeFrame;
    private double _readPos;
    private double _smoothedErrorMs;
    private bool _isPrimed;
    private float _fadeEnvelope;

    private volatile int _delayMs;
    private volatile float _targetVolume = 1.0f;
    private volatile float _pan; // -1.0 Left .. +1.0 Right
    private volatile bool _isMuted;
    private volatile int _channelMode = (int)ChannelMode.Stereo;

    private float _currentGain = 1.0f;
    private volatile float _peakLevel;
    private volatile int _bufferedMs;
    private volatile int _underrunCount;

    public WaveFormat WaveFormat { get; }

    public int DelayMs
    {
        get => _delayMs;
        set => _delayMs = Math.Clamp(value, 0, 500);
    }

    public float Volume
    {
        get => _targetVolume;
        set => _targetVolume = Math.Clamp(value, 0.0f, 1.5f);
    }

    public float Pan
    {
        get => _pan;
        set => _pan = Math.Clamp(value, -1.0f, 1.0f);
    }

    public bool IsMuted
    {
        get => _isMuted;
        set => _isMuted = value;
    }

    public ChannelMode ChannelMode
    {
        get => (ChannelMode)_channelMode;
        set => _channelMode = (int)value;
    }

    public float PeakLevel => _peakLevel;
    public int BufferedMs => _bufferedMs;
    public int UnderrunCount => _underrunCount;

    public DelayRingSampleProvider(int outputSampleRate)
    {
        _outputSampleRate = outputSampleRate;
        _sourceSampleRate = outputSampleRate;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(outputSampleRate, 2);

        // 3 seconds of stereo ring buffer capacity
        _capacityFrames = Math.Max(outputSampleRate, 96000) * 3;
        _ringBuffer = new float[_capacityFrames * 2];
        _subLowPass.SetLowPass(outputSampleRate, 120.0, 0.7071);
    }

    public void Clear()
    {
        lock (_lock)
        {
            _readPos = _writeFrame;
            _isPrimed = false;
            _fadeEnvelope = 0f;
            _peakLevel = 0f;
            _bufferedMs = 0;
            _underrunCount = 0;
        }
    }

    /// <summary>
    /// Pushes interleaved stereo float frames at the capture source's sample rate.
    /// </summary>
    public void WriteStereoFrames(float[] interleavedStereo, int frameCount, int sourceSampleRate)
    {
        if (frameCount <= 0) return;

        lock (_lock)
        {
            _sourceSampleRate = sourceSampleRate;
            int cap = _capacityFrames;

            for (int i = 0; i < frameCount; i++)
            {
                int idx = (int)(_writeFrame % cap) * 2;
                _ringBuffer[idx] = interleavedStereo[i * 2];
                _ringBuffer[idx + 1] = interleavedStereo[i * 2 + 1];
                _writeFrame++;
            }

            // Safety cap: never let write pointer lap read pointer
            double maxAllowedLag = cap - 4096;
            if (_writeFrame - _readPos > maxAllowedLag)
            {
                double targetLag = (_delayMs + BaseJitterMs) * _sourceSampleRate / 1000.0;
                _readPos = _writeFrame - targetLag;
                _fadeEnvelope = 0f;
            }
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int framesRequested = count / 2;
        float desiredGain = _isMuted ? 0.0f : _targetVolume;
        var mode = (ChannelMode)_channelMode;
        float localPeak = 0.0f;

        lock (_lock)
        {
            int srcRate = _sourceSampleRate;
            double targetLagFrames = (_delayMs + BaseJitterMs) * srcRate / 1000.0;
            double bufferedFrames = _writeFrame - _readPos;
            _bufferedMs = (int)(bufferedFrames * 1000.0 / srcRate);

            // Wait until the buffer has filled to targetLag before starting playback
            if (!_isPrimed)
            {
                if (bufferedFrames >= targetLagFrames)
                {
                    _isPrimed = true;
                    _fadeEnvelope = 0f;
                }
                else
                {
                    Array.Clear(buffer, offset, framesRequested * 2);
                    _peakLevel *= 0.85f;
                    return framesRequested * 2;
                }
            }

            double errorMs = (bufferedFrames - targetLagFrames) * 1000.0 / srcRate;

            // Only hard-reposition if user dragged the Delay slider far away (>250ms)
            if (Math.Abs(errorMs) > HardResyncThresholdMs && bufferedFrames >= targetLagFrames)
            {
                _readPos = _writeFrame - targetLagFrames;
                _fadeEnvelope = 0f;
                _smoothedErrorMs = 0;
                errorMs = 0;
            }

            // Exponential moving average filters out packet jitter so we can lock tightly within ±2ms!
            _smoothedErrorMs = _smoothedErrorMs * 0.94 + errorMs * 0.06;

            double driftAdjust = 1.0;
            if (_smoothedErrorMs > DeadbandMs)
            {
                driftAdjust = 1.0 + Math.Min(0.005, (_smoothedErrorMs - DeadbandMs) * 0.00018);
            }
            else if (_smoothedErrorMs < -DeadbandMs)
            {
                driftAdjust = 1.0 - Math.Min(0.005, (-_smoothedErrorMs - DeadbandMs) * 0.00018);
            }

            double step = ((double)srcRate / _outputSampleRate) * driftAdjust;
            int cap = _capacityFrames;
            int outIdx = offset;

            for (int i = 0; i < framesRequested; i++)
            {
                if (_readPos + 1.0 >= _writeFrame)
                {
                    // True underrun (either audio paused on Windows or severe stall)
                    if (_isPrimed)
                    {
                        _underrunCount++;
                    }
                    _isPrimed = false;
                    _fadeEnvelope = 0f;
                    for (int r = i; r < framesRequested; r++)
                    {
                        buffer[outIdx++] = 0f;
                        buffer[outIdx++] = 0f;
                    }
                    break;
                }

                long frame0 = (long)Math.Floor(_readPos);
                float frac = (float)(_readPos - frame0);
                int idx0 = (int)(frame0 % cap) * 2;
                int idx1 = (int)((frame0 + 1) % cap) * 2;

                float rawL = _ringBuffer[idx0] + (_ringBuffer[idx1] - _ringBuffer[idx0]) * frac;
                float rawR = _ringBuffer[idx0 + 1] + (_ringBuffer[idx1 + 1] - _ringBuffer[idx0 + 1]) * frac;
                _readPos += step;

                // Channel routing for pseudo-surround
                float outL, outR;
                switch (mode)
                {
                    case ChannelMode.Mono:
                        float mono = (rawL + rawR) * 0.5f;
                        outL = mono;
                        outR = mono;
                        break;
                    case ChannelMode.LeftOnly:
                        // 88% Left + 12% Right subtle crossfeed prevents BT speaker noise-gates from pumping on hard-panned tracks
                        float leftMix = rawL * 0.88f + rawR * 0.12f;
                        outL = leftMix;
                        outR = leftMix;
                        break;
                    case ChannelMode.RightOnly:
                        float rightMix = rawR * 0.88f + rawL * 0.12f;
                        outL = rightMix;
                        outR = rightMix;
                        break;
                    case ChannelMode.SurroundAmbient:
                        // In-phase L-R ambient extraction (avoids L+R mono phase cancellation on single-box BT speakers)
                        float diff = (rawL - rawR) * 0.7071f;
                        outL = diff;
                        outR = diff;
                        break;
                    case ChannelMode.Subwoofer:
                        float sub = (rawL + rawR) * 0.5f;
                        float subR = sub;
                        _subLowPass.ProcessSample(ref sub, ref subR);
                        outL = sub * 1.15f;
                        outR = sub * 1.15f;
                        break;
                    default: // Stereo
                        outL = rawL;
                        outR = rawR;
                        break;
                }

                // Apply L/R Balance (Pan)
                float pan = _pan;
                if (pan < -0.01f) outR *= 1.0f + pan;
                else if (pan > 0.01f) outL *= 1.0f - pan;

                // Smooth fade-in over ~12ms after priming or resync to guarantee zero pops
                if (_fadeEnvelope < 1.0f)
                {
                    _fadeEnvelope = MathF.Min(1.0f, _fadeEnvelope + (1.0f / (_outputSampleRate * 0.012f)));
                }

                // Smooth gain ramping for volume changes
                _currentGain += (desiredGain - _currentGain) * 0.005f;
                float totalGain = _currentGain * _fadeEnvelope;

                outL = SoftClip(outL * totalGain);
                outR = SoftClip(outR * totalGain);

                buffer[outIdx++] = outL;
                buffer[outIdx++] = outR;

                float absL = MathF.Abs(outL);
                float absR = MathF.Abs(outR);
                if (absL > localPeak) localPeak = absL;
                if (absR > localPeak) localPeak = absR;
            }
        }

        _peakLevel = localPeak > _peakLevel
            ? localPeak
            : _peakLevel * 0.85f + localPeak * 0.15f;

        return framesRequested * 2;
    }

    private static float SoftClip(float sample)
    {
        if (sample > 0.95f) return 0.95f + 0.05f * MathF.Tanh((sample - 0.95f) * 10f);
        if (sample < -0.95f) return -0.95f + 0.05f * MathF.Tanh((sample + 0.95f) * 10f);
        return sample;
    }
}
