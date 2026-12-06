namespace SoundSync.Audio;

/// <summary>
/// Stereo biquad filter (Audio EQ Cookbook) for real-time peaking, low-shelf, high-shelf, and low-pass filtering.
/// </summary>
public sealed class StereoBiquad
{
    private float _b0 = 1f, _b1, _b2, _a1, _a2;
    private float _x1L, _x2L, _y1L, _y2L;
    private float _x1R, _x2R, _y1R, _y2R;

    public void SetPeaking(double sampleRate, double freq, double q, double gainDb)
    {
        if (Math.Abs(gainDb) < 0.05)
        {
            SetBypass();
            return;
        }

        double a = Math.Pow(10.0, gainDb / 40.0);
        double w0 = 2.0 * Math.PI * freq / sampleRate;
        double cosW0 = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * q);

        double b0 = 1.0 + alpha * a;
        double b1 = -2.0 * cosW0;
        double b2 = 1.0 - alpha * a;
        double a0 = 1.0 + alpha / a;
        double a1 = -2.0 * cosW0;
        double a2 = 1.0 - alpha / a;

        SetCoefficients(b0, b1, b2, a0, a1, a2);
    }

    public void SetLowShelf(double sampleRate, double freq, double gainDb)
    {
        if (Math.Abs(gainDb) < 0.05)
        {
            SetBypass();
            return;
        }

        double a = Math.Pow(10.0, gainDb / 40.0);
        double w0 = 2.0 * Math.PI * freq / sampleRate;
        double cosW0 = Math.Cos(w0);
        double sinW0 = Math.Sin(w0);
        double alpha = sinW0 / 2.0 * Math.Sqrt(2.0);
        double twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;

        double b0 = a * ((a + 1.0) - (a - 1.0) * cosW0 + twoSqrtAAlpha);
        double b1 = 2.0 * a * ((a - 1.0) - (a + 1.0) * cosW0);
        double b2 = a * ((a + 1.0) - (a - 1.0) * cosW0 - twoSqrtAAlpha);
        double a0 = (a + 1.0) + (a - 1.0) * cosW0 + twoSqrtAAlpha;
        double a1 = -2.0 * ((a - 1.0) + (a + 1.0) * cosW0);
        double a2 = (a + 1.0) + (a - 1.0) * cosW0 - twoSqrtAAlpha;

        SetCoefficients(b0, b1, b2, a0, a1, a2);
    }

    public void SetHighShelf(double sampleRate, double freq, double gainDb)
    {
        if (Math.Abs(gainDb) < 0.05)
        {
            SetBypass();
            return;
        }

        double a = Math.Pow(10.0, gainDb / 40.0);
        double w0 = 2.0 * Math.PI * freq / sampleRate;
        double cosW0 = Math.Cos(w0);
        double sinW0 = Math.Sin(w0);
        double alpha = sinW0 / 2.0 * Math.Sqrt(2.0);
        double twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;

        double b0 = a * ((a + 1.0) + (a - 1.0) * cosW0 + twoSqrtAAlpha);
        double b1 = -2.0 * a * ((a - 1.0) + (a + 1.0) * cosW0);
        double b2 = a * ((a + 1.0) + (a - 1.0) * cosW0 - twoSqrtAAlpha);
        double a0 = (a + 1.0) - (a - 1.0) * cosW0 + twoSqrtAAlpha;
        double a1 = 2.0 * ((a - 1.0) - (a + 1.0) * cosW0);
        double a2 = (a + 1.0) - (a - 1.0) * cosW0 - twoSqrtAAlpha;

        SetCoefficients(b0, b1, b2, a0, a1, a2);
    }

    public void SetLowPass(double sampleRate, double freq, double q = 0.7071)
    {
        double w0 = 2.0 * Math.PI * freq / sampleRate;
        double cosW0 = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * q);

        double b0 = (1.0 - cosW0) / 2.0;
        double b1 = 1.0 - cosW0;
        double b2 = (1.0 - cosW0) / 2.0;
        double a0 = 1.0 + alpha;
        double a1 = -2.0 * cosW0;
        double a2 = 1.0 - alpha;

        SetCoefficients(b0, b1, b2, a0, a1, a2);
    }

    public void SetBypass()
    {
        _b0 = 1f; _b1 = 0f; _b2 = 0f; _a1 = 0f; _a2 = 0f;
    }

    private void SetCoefficients(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        _b0 = (float)(b0 / a0);
        _b1 = (float)(b1 / a0);
        _b2 = (float)(b2 / a0);
        _a1 = (float)(a1 / a0);
        _a2 = (float)(a2 / a0);
    }

    public void ProcessSample(ref float l, ref float r)
    {
        float yL = _b0 * l + _b1 * _x1L + _b2 * _x2L - _a1 * _y1L - _a2 * _y2L;
        _x2L = _x1L; _x1L = l;
        _y2L = _y1L; _y1L = yL;
        l = yL;

        float yR = _b0 * r + _b1 * _x1R + _b2 * _x2R - _a1 * _y1R - _a2 * _y2R;
        _x2R = _x1R; _x1R = r;
        _y2R = _y1R; _y1R = yR;
        r = yR;
    }
}

/// <summary>
/// Master 5-band Graphic EQ (60Hz, 230Hz, 910Hz, 3.6kHz, 12kHz) + Stereo Width + Master Gain.
/// </summary>
public sealed class MasterDspProcessor
{
    private readonly object _lock = new();
    private readonly StereoBiquad _band60 = new();
    private readonly StereoBiquad _band230 = new();
    private readonly StereoBiquad _band910 = new();
    private readonly StereoBiquad _band3600 = new();
    private readonly StereoBiquad _band12000 = new();

    private int _sampleRate = 48000;
    private double _db60, _db230, _db910, _db3600, _db12000;
    private float _stereoWidth = 1.0f; // 0.0 (mono) .. 1.0 (normal) .. 1.6 (wide surround)
    private float _masterGain = 1.0f;
    private bool _eqEnabled = true;

    public bool EqEnabled
    {
        get => _eqEnabled;
        set { lock (_lock) { _eqEnabled = value; } }
    }

    public float StereoWidth
    {
        get => _stereoWidth;
        set { lock (_lock) { _stereoWidth = Math.Clamp(value, 0f, 1.6f); } }
    }

    public float MasterGain
    {
        get => _masterGain;
        set { lock (_lock) { _masterGain = Math.Clamp(value, 0f, 1.5f); } }
    }

    public void SetBands(double db60, double db230, double db910, double db3600, double db12000)
    {
        lock (_lock)
        {
            _db60 = Math.Clamp(db60, -12, 12);
            _db230 = Math.Clamp(db230, -12, 12);
            _db910 = Math.Clamp(db910, -12, 12);
            _db3600 = Math.Clamp(db3600, -12, 12);
            _db12000 = Math.Clamp(db12000, -12, 12);
            RebuildFilters();
        }
    }

    private void RebuildFilters()
    {
        _band60.SetLowShelf(_sampleRate, 60.0, _db60);
        _band230.SetPeaking(_sampleRate, 230.0, 1.1, _db230);
        _band910.SetPeaking(_sampleRate, 910.0, 1.1, _db910);
        _band3600.SetPeaking(_sampleRate, 3600.0, 1.1, _db3600);
        _band12000.SetHighShelf(_sampleRate, 12000.0, _db12000);
    }

    public void ProcessInPlace(float[] stereoInterleaved, int frameCount, int sampleRate)
    {
        if (frameCount <= 0) return;

        lock (_lock)
        {
            if (_sampleRate != sampleRate && sampleRate >= 8000)
            {
                _sampleRate = sampleRate;
                RebuildFilters();
            }

            bool applyEq = _eqEnabled &&
                (Math.Abs(_db60) >= 0.05 || Math.Abs(_db230) >= 0.05 || Math.Abs(_db910) >= 0.05 ||
                 Math.Abs(_db3600) >= 0.05 || Math.Abs(_db12000) >= 0.05);
            bool applyWidth = Math.Abs(_stereoWidth - 1.0f) >= 0.01f;
            float gain = _masterGain;

            if (!applyEq && !applyWidth && Math.Abs(gain - 1.0f) < 0.005f)
                return;

            for (int i = 0; i < frameCount; i++)
            {
                float l = stereoInterleaved[i * 2];
                float r = stereoInterleaved[i * 2 + 1];

                if (applyEq)
                {
                    _band60.ProcessSample(ref l, ref r);
                    _band230.ProcessSample(ref l, ref r);
                    _band910.ProcessSample(ref l, ref r);
                    _band3600.ProcessSample(ref l, ref r);
                    _band12000.ProcessSample(ref l, ref r);
                }

                if (applyWidth)
                {
                    float mid = (l + r) * 0.5f;
                    float side = (l - r) * 0.5f * _stereoWidth;
                    // Normalize headroom when widening >100% so hard-panned L/R songs never clip
                    float widthNorm = _stereoWidth > 1.0f ? 1.0f / (0.5f + 0.5f * _stereoWidth) : 1.0f;
                    l = (mid + side) * widthNorm;
                    r = (mid - side) * widthNorm;
                }

                l = SoftClip(l * gain);
                r = SoftClip(r * gain);

                stereoInterleaved[i * 2] = l;
                stereoInterleaved[i * 2 + 1] = r;
            }
        }
    }

    private static float SoftClip(float s)
    {
        if (s > 0.95f) return 0.95f + 0.05f * MathF.Tanh((s - 0.95f) * 10f);
        if (s < -0.95f) return -0.95f + 0.05f * MathF.Tanh((s + 0.95f) * 10f);
        return s;
    }
}
