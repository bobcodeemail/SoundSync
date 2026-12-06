package com.soundsync.android

import kotlin.math.*

class StereoBiquad {
    private var b0 = 1f
    private var b1 = 0f
    private var b2 = 0f
    private var a1 = 0f
    private var a2 = 0f

    private var x1L = 0f; private var x2L = 0f; private var y1L = 0f; private var y2L = 0f
    private var x1R = 0f; private var x2R = 0f; private var y1R = 0f; private var y2R = 0f

    fun setBypass() { b0 = 1f; b1 = 0f; b2 = 0f; a1 = 0f; a2 = 0f }

    fun setLowShelf(sampleRate: Double, freq: Double, gainDb: Double) {
        if (abs(gainDb) < 0.05) { setBypass(); return }
        val a = 10.0.pow(gainDb / 40.0)
        val w0 = 2.0 * PI * freq / sampleRate
        val cosW0 = cos(w0)
        val alpha = sin(w0) / 2.0 * sqrt(2.0)
        val twoSqrtAAlpha = 2.0 * sqrt(a) * alpha
        setCoeffs(
            a * ((a + 1) - (a - 1) * cosW0 + twoSqrtAAlpha),
            2 * a * ((a - 1) - (a + 1) * cosW0),
            a * ((a + 1) - (a - 1) * cosW0 - twoSqrtAAlpha),
            (a + 1) + (a - 1) * cosW0 + twoSqrtAAlpha,
            -2 * ((a - 1) + (a + 1) * cosW0),
            (a + 1) + (a - 1) * cosW0 - twoSqrtAAlpha
        )
    }

    fun setPeaking(sampleRate: Double, freq: Double, q: Double, gainDb: Double) {
        if (abs(gainDb) < 0.05) { setBypass(); return }
        val a = 10.0.pow(gainDb / 40.0)
        val w0 = 2.0 * PI * freq / sampleRate
        val cosW0 = cos(w0)
        val alpha = sin(w0) / (2.0 * q)
        setCoeffs(
            1 + alpha * a, -2 * cosW0, 1 - alpha * a,
            1 + alpha / a, -2 * cosW0, 1 - alpha / a
        )
    }

    fun setHighShelf(sampleRate: Double, freq: Double, gainDb: Double) {
        if (abs(gainDb) < 0.05) { setBypass(); return }
        val a = 10.0.pow(gainDb / 40.0)
        val w0 = 2.0 * PI * freq / sampleRate
        val cosW0 = cos(w0)
        val alpha = sin(w0) / 2.0 * sqrt(2.0)
        val twoSqrtAAlpha = 2.0 * sqrt(a) * alpha
        setCoeffs(
            a * ((a + 1) + (a - 1) * cosW0 + twoSqrtAAlpha),
            -2 * a * ((a - 1) + (a + 1) * cosW0),
            a * ((a + 1) + (a - 1) * cosW0 - twoSqrtAAlpha),
            (a + 1) - (a - 1) * cosW0 + twoSqrtAAlpha,
            2 * ((a - 1) - (a + 1) * cosW0),
            (a + 1) - (a - 1) * cosW0 - twoSqrtAAlpha
        )
    }

    fun setLowPass(sampleRate: Double, freq: Double, q: Double = 0.7071) {
        val w0 = 2.0 * PI * freq / sampleRate
        val cosW0 = cos(w0)
        val alpha = sin(w0) / (2.0 * q)
        setCoeffs(
            (1 - cosW0) / 2.0, 1 - cosW0, (1 - cosW0) / 2.0,
            1 + alpha, -2 * cosW0, 1 - alpha
        )
    }

    private fun setCoeffs(b0d: Double, b1d: Double, b2d: Double, a0d: Double, a1d: Double, a2d: Double) {
        b0 = (b0d / a0d).toFloat()
        b1 = (b1d / a0d).toFloat()
        b2 = (b2d / a0d).toFloat()
        a1 = (a1d / a0d).toFloat()
        a2 = (a2d / a0d).toFloat()
    }

    fun processL(x: Float): Float {
        val y = b0 * x + b1 * x1L + b2 * x2L - a1 * y1L - a2 * y2L
        x2L = x1L; x1L = x; y2L = y1L; y1L = y
        return y
    }

    fun processR(x: Float): Float {
        val y = b0 * x + b1 * x1R + b2 * x2R - a1 * y1R - a2 * y2R
        x2R = x1R; x1R = x; y2R = y1R; y1R = y
        return y
    }
}

class RingAudioEngine(private val outSampleRate: Int = 48000) {
    private val baseJitterMs = 45.0
    private val capacity = 48000 * 3
    private val ringL = FloatArray(capacity)
    private val ringR = FloatArray(capacity)
    private val lock = Any()

    private var writeFrame = 0L
    private var readPos = 0.0
    private var srcSampleRate = 48000
    private var smoothedErrorMs = 0.0
    private var hasStarted = false
    private var fadeEnv = 0f

    private val bassFilter = StereoBiquad()
    private val midFilter = StereoBiquad()
    private val trebleFilter = StereoBiquad()
    private val subFilter = StereoBiquad().apply { setLowPass(outSampleRate.toDouble(), 120.0) }

    @Volatile var volume: Float = 1.0f
    @Volatile var isMuted: Boolean = false
    @Volatile var delayMs: Int = 0
    @Volatile var channelMode: String = "stereo"
    @Volatile var peakLevel: Float = 0f

    private var pingSamplesRemaining = 0
    private var pingCursor = 0

    fun reset() {
        synchronized(lock) {
            writeFrame = 0L
            readPos = 0.0
            smoothedErrorMs = 0.0
            hasStarted = false
            fadeEnv = 0f
            peakLevel = 0f
        }
    }

    fun updateEq(bassDb: Double, midDb: Double, trebleDb: Double) {
        synchronized(lock) {
            bassFilter.setLowShelf(outSampleRate.toDouble(), 100.0, bassDb)
            midFilter.setPeaking(outSampleRate.toDouble(), 1000.0, 1.0, midDb)
            trebleFilter.setHighShelf(outSampleRate.toDouble(), 8000.0, trebleDb)
        }
    }

    fun applyDelayImmediate(newDelayMs: Int) {
        delayMs = newDelayMs.coerceIn(0, 500)
        synchronized(lock) {
            if (!hasStarted) return
            val targetLag = ((delayMs + baseJitterMs) * srcSampleRate) / 1000.0
            if (writeFrame >= targetLag) {
                readPos = writeFrame - targetLag
                smoothedErrorMs = 0.0
                fadeEnv = 0f
            }
        }
    }

    fun triggerPing() {
        synchronized(lock) {
            pingCursor = 0
            pingSamplesRemaining = (outSampleRate * 0.45).toInt()
        }
    }

    fun writePcm16Packet(data: ByteArray) {
        if (data.size <= 8) return
        val sr = (data[0].toInt() and 0xFF) or
            ((data[1].toInt() and 0xFF) shl 8) or
            ((data[2].toInt() and 0xFF) shl 16) or
            ((data[3].toInt() and 0xFF) shl 24)
        val pcmBytes = data.size - 8
        val frames = pcmBytes / 4
        if (frames <= 0) return

        synchronized(lock) {
            if (sr in 8000..192000) srcSampleRate = sr
            var offset = 8
            val inv = 1f / 32768f
            for (i in 0 until frames) {
                val l16 = ((data[offset].toInt() and 0xFF) or ((data[offset + 1].toInt() and 0xFF) shl 8)).toShort()
                val r16 = ((data[offset + 2].toInt() and 0xFF) or ((data[offset + 3].toInt() and 0xFF) shl 8)).toShort()
                offset += 4
                val idx = (writeFrame % capacity).toInt()
                ringL[idx] = l16 * inv
                ringR[idx] = r16 * inv
                writeFrame++
            }
            val maxLag = capacity - 4096
            if (writeFrame - readPos > maxLag) {
                val targetLag = ((delayMs + baseJitterMs) * srcSampleRate) / 1000.0
                readPos = writeFrame - targetLag
                smoothedErrorMs = 0.0
                fadeEnv = 0f
            }
        }
    }

    fun readPcm16(outBuf: ShortArray, frameCount: Int) {
        val desiredGain = if (isMuted) 0f else volume
        val mode = channelMode
        var localPeak = 0f

        synchronized(lock) {
            val targetLag = ((delayMs + baseJitterMs) * srcSampleRate) / 1000.0
            val buffered = writeFrame - readPos

            // Only prime ONCE at initial stream start (never stall for 160ms on momentary Wi-Fi dips!)
            if (!hasStarted) {
                if (buffered >= targetLag) {
                    hasStarted = true
                    readPos = writeFrame - targetLag
                    fadeEnv = 0f
                } else {
                    for (i in 0 until frameCount * 2) outBuf[i] = 0
                    mixPingOnly(outBuf, frameCount)
                    peakLevel *= 0.85f
                    return
                }
            }

            val errorMs = ((buffered - targetLag) * 1000.0) / srcSampleRate
            if (abs(errorMs) > 220.0 && buffered >= targetLag) {
                readPos = writeFrame - targetLag
                smoothedErrorMs = 0.0
                fadeEnv = 0f
            }

            smoothedErrorMs = smoothedErrorMs * 0.94 + errorMs * 0.06
            val drift = when {
                smoothedErrorMs > 2.0 -> 1.0 + min(0.005, (smoothedErrorMs - 2.0) * 0.00018)
                smoothedErrorMs < -2.0 -> 1.0 - min(0.005, (-smoothedErrorMs - 2.0) * 0.00018)
                else -> 1.0
            }

            val step = (srcSampleRate.toDouble() / outSampleRate.toDouble()) * drift

            for (i in 0 until frameCount) {
                var sL = 0f
                var sR = 0f

                if (readPos + 1.0 < writeFrame) {
                    val f0 = floor(readPos).toLong()
                    val frac = (readPos - f0).toFloat()
                    val i0 = (f0 % capacity).toInt()
                    val i1 = ((f0 + 1) % capacity).toInt()
                    val rawL = ringL[i0] + (ringL[i1] - ringL[i0]) * frac
                    val rawR = ringR[i0] + (ringR[i1] - ringR[i0]) * frac
                    readPos += step

                    when (mode) {
                        "mono" -> { val m = (rawL + rawR) * 0.5f; sL = m; sR = m }
                        "left" -> { val m = rawL * 0.88f + rawR * 0.12f; sL = m; sR = m }
                        "right" -> { val m = rawR * 0.88f + rawL * 0.12f; sL = m; sR = m }
                        "surround" -> { val d = (rawL - rawR) * 0.7071f; sL = d; sR = d }
                        "subwoofer" -> {
                            val m = (rawL + rawR) * 0.5f
                            val sub = subFilter.processL(m) * 1.15f
                            sL = sub; sR = sub
                        }
                        else -> { sL = rawL; sR = rawR }
                    }

                    sL = trebleFilter.processL(midFilter.processL(bassFilter.processL(sL)))
                    sR = trebleFilter.processR(midFilter.processR(bassFilter.processR(sR)))

                    if (fadeEnv < 1f) fadeEnv = min(1f, fadeEnv + 0.005f)
                    val g = desiredGain * fadeEnv
                    sL *= g
                    sR *= g
                } else {
                    // Gently fade down on brief empty frame without resetting hasStarted
                    fadeEnv = max(0f, fadeEnv - 0.02f)
                }

                if (pingSamplesRemaining > 0) {
                    val freq = if (pingCursor < outSampleRate * 0.14) 660.0 else 880.0
                    val env = exp(-pingCursor / (outSampleRate * 0.18)).toFloat()
                    val chime = (sin(2.0 * PI * freq * pingCursor / outSampleRate) * 0.4 * env).toFloat()
                    sL += chime
                    sR += chime
                    pingCursor++
                    pingSamplesRemaining--
                }

                sL = softClip(sL)
                sR = softClip(sR)

                val a = max(abs(sL), abs(sR))
                if (a > localPeak) localPeak = a

                outBuf[i * 2] = (sL * 32767f).toInt().coerceIn(-32768, 32767).toShort()
                outBuf[i * 2 + 1] = (sR * 32767f).toInt().coerceIn(-32768, 32767).toShort()
            }
        }

        peakLevel = if (localPeak > peakLevel) localPeak else peakLevel * 0.82f + localPeak * 0.18f
    }

    private fun mixPingOnly(outBuf: ShortArray, frameCount: Int) {
        if (pingSamplesRemaining <= 0) return
        for (i in 0 until frameCount) {
            if (pingSamplesRemaining <= 0) break
            val freq = if (pingCursor < outSampleRate * 0.14) 660.0 else 880.0
            val env = exp(-pingCursor / (outSampleRate * 0.18)).toFloat()
            val chime = (sin(2.0 * PI * freq * pingCursor / outSampleRate) * 0.4 * env).toFloat()
            val s = (chime * 32767f).toInt().coerceIn(-32768, 32767).toShort()
            outBuf[i * 2] = s
            outBuf[i * 2 + 1] = s
            pingCursor++
            pingSamplesRemaining--
        }
    }

    private fun softClip(s: Float): Float = when {
        s > 0.95f -> 0.95f + 0.05f * tanh(((s - 0.95f) * 10f).toDouble()).toFloat()
        s < -0.95f -> -0.95f + 0.05f * tanh(((s + 0.95f) * 10f).toDouble()).toFloat()
        else -> s
    }
}
