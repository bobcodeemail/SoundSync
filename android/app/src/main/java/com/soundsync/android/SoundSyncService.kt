package com.soundsync.android

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.os.Build
import android.os.IBinder
import android.os.PowerManager
import android.os.Process
import androidx.core.app.NotificationCompat
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okio.ByteString
import org.json.JSONObject
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean

class SoundSyncService : Service() {

    companion object {
        const val ACTION_START = "com.soundsync.android.START"
        const val ACTION_STOP = "com.soundsync.android.STOP"
        const val EXTRA_IP = "ip"
        const val EXTRA_PORT = "port"
        const val EXTRA_NAME = "name"

        private const val CHANNEL_ID = "soundsync_playback"
        private const val NOTIF_ID = 1001

        val engine = RingAudioEngine(48000)

        @Volatile var isConnected: Boolean = false
        @Volatile var statusMessage: String = "Disconnected"
        @Volatile private var activeInstance: SoundSyncService? = null

        var onStatusChanged: ((Boolean, String) -> Unit)? = null

        fun sendMediaAction(action: String) {
            activeInstance?.sendJson(JSONObject().apply {
                put("type", "media")
                put("action", action)
            })
        }

        fun sendNameUpdate(name: String) {
            activeInstance?.sendJson(JSONObject().apply {
                put("name", name)
            })
        }
    }

    private val client = OkHttpClient.Builder()
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .connectTimeout(8, TimeUnit.SECONDS)
        .pingInterval(20, TimeUnit.SECONDS)
        .build()

    private var webSocket: WebSocket? = null
    private var audioTrack: AudioTrack? = null
    private var audioThread: Thread? = null
    private val running = AtomicBoolean(false)
    private val userStopped = AtomicBoolean(false)
    private var wakeLock: PowerManager.WakeLock? = null
    private var speakerName: String = "Android Speaker"
    private var lastIp: String = ""
    private var lastPort: Int = 8765
    private val reconnectHandler = android.os.Handler(android.os.Looper.getMainLooper())

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        activeInstance = this
        createNotificationChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_STOP -> {
                userStopped.set(true)
                reconnectHandler.removeCallbacksAndMessages(null)
                stopStreaming()
                stopForeground(STOP_FOREGROUND_REMOVE)
                stopSelf()
                return START_NOT_STICKY
            }
            ACTION_START -> {
                userStopped.set(false)
                reconnectHandler.removeCallbacksAndMessages(null)
                val ip = intent.getStringExtra(EXTRA_IP)?.trim().orEmpty()
                val port = intent.getIntExtra(EXTRA_PORT, 8765)
                lastIp = ip
                lastPort = port
                speakerName = intent.getStringExtra(EXTRA_NAME)?.trim().takeUnless { it.isNullOrEmpty() }
                    ?: "Android Speaker"

                val notif = buildNotification("Connecting to $ip:$port...")
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    startForeground(NOTIF_ID, notif, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK)
                } else {
                    startForeground(NOTIF_ID, notif)
                }
                startStreaming(ip, port)
            }
        }
        return START_NOT_STICKY
    }

    private fun startStreaming(ip: String, port: Int) {
        stopStreaming()
        engine.reset()

        val pm = getSystemService(Context.POWER_SERVICE) as PowerManager
        wakeLock = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "SoundSync::AudioStream").apply {
            acquire()
        }

        running.set(true)
        startAudioTrackThread()

        updateStatus(false, "Connecting to $ip:$port...")
        val request = Request.Builder()
            .url("ws://$ip:$port/ws")
            .build()

        webSocket = client.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(ws: WebSocket, response: Response) {
                updateStatus(true, "Connected to $ip:$port (Background playback active)")
                updateNotification("Streaming live from $ip:$port")
                sendJson(JSONObject().apply { put("name", speakerName) })
            }

            override fun onMessage(ws: WebSocket, bytes: ByteString) {
                engine.writePcm16Packet(bytes.toByteArray())
            }

            override fun onMessage(ws: WebSocket, text: String) {
                try {
                    val obj = JSONObject(text)
                    if (obj.optString("type") == "ping") {
                        engine.triggerPing()
                    }
                } catch (_: Exception) { }
            }

            override fun onClosing(ws: WebSocket, code: Int, reason: String) {
                ws.close(1000, null)
                updateStatus(false, "Disconnected from PC.")
                scheduleReconnectIfNeeded()
            }

            override fun onFailure(ws: WebSocket, t: Throwable, response: Response?) {
                updateStatus(false, "Reconnecting... (${t.message ?: "Wi-Fi drop"})")
                scheduleReconnectIfNeeded()
            }
        })
    }

    private fun scheduleReconnectIfNeeded() {
        if (userStopped.get() || lastIp.isEmpty()) return
        reconnectHandler.removeCallbacksAndMessages(null)
        reconnectHandler.postDelayed({
            if (!userStopped.get() && !isConnected) {
                startStreaming(lastIp, lastPort)
            }
        }, 2000)
    }

    private fun startAudioTrackThread() {
        val minBuf = AudioTrack.getMinBufferSize(
            48000,
            AudioFormat.CHANNEL_OUT_STEREO,
            AudioFormat.ENCODING_PCM_16BIT
        )
        val track = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                    .build()
            )
            .setAudioFormat(
                AudioFormat.Builder()
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(48000)
                    .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
                    .build()
            )
            .setBufferSizeInBytes(maxOf(minBuf, 48000 * 4 / 50)) // Minimal ~20-30ms hardware buffer
            .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
            .setTransferMode(AudioTrack.MODE_STREAM)
            .build()

        audioTrack = track
        track.play()

        audioThread = Thread {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
            val chunkFrames = 480 // 10ms chunks for tight, smooth streaming
            val pcmBuf = ShortArray(chunkFrames * 2)
            while (running.get()) {
                engine.readPcm16(pcmBuf, chunkFrames)
                try {
                    track.write(pcmBuf, 0, pcmBuf.size, AudioTrack.WRITE_BLOCKING)
                } catch (_: Exception) {
                    break
                }
            }
        }.apply {
            name = "SoundSyncAudioThread"
            start()
        }
    }

    private fun stopStreaming() {
        running.set(false)
        try { webSocket?.close(1000, "User stopped") } catch (_: Exception) {}
        webSocket = null

        try { audioThread?.join(300) } catch (_: Exception) {}
        audioThread = null

        try {
            audioTrack?.pause()
            audioTrack?.flush()
            audioTrack?.release()
        } catch (_: Exception) {}
        audioTrack = null

        try {
            if (wakeLock?.isHeld == true) wakeLock?.release()
        } catch (_: Exception) {}
        wakeLock = null

        updateStatus(false, "Disconnected")
    }

    fun sendJson(obj: JSONObject) {
        try { webSocket?.send(obj.toString()) } catch (_: Exception) {}
    }

    private fun updateStatus(connected: Boolean, msg: String) {
        isConnected = connected
        statusMessage = msg
        onStatusChanged?.invoke(connected, msg)
    }

    private fun createNotificationChannel() {
        val nm = getSystemService(NotificationManager::class.java)
        val channel = NotificationChannel(
            CHANNEL_ID,
            "SoundSync Audio Playback",
            NotificationManager.IMPORTANCE_LOW
        )
        nm.createNotificationChannel(channel)
    }

    private fun buildNotification(text: String): Notification {
        val openIntent = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setContentTitle("SoundSync")
            .setContentText(text)
            .setSmallIcon(android.R.drawable.ic_lock_silent_mode_off)
            .setContentIntent(openIntent)
            .setOngoing(true)
            .build()
    }

    private fun updateNotification(text: String) {
        val nm = getSystemService(NotificationManager::class.java)
        nm.notify(NOTIF_ID, buildNotification(text))
    }

    override fun onTaskRemoved(rootIntent: Intent?) {
        userStopped.set(true)
        reconnectHandler.removeCallbacksAndMessages(null)
        stopStreaming()
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
        super.onTaskRemoved(rootIntent)
    }

    override fun onDestroy() {
        userStopped.set(true)
        reconnectHandler.removeCallbacksAndMessages(null)
        stopStreaming()
        if (activeInstance == this) activeInstance = null
        super.onDestroy()
    }
}
