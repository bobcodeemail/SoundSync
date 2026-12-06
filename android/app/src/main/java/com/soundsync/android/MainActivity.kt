package com.soundsync.android

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.ColorStateList
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.View
import android.view.ViewGroup
import android.widget.*
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.app.ActivityCompat
import androidx.core.content.ContextCompat
import com.google.android.material.button.MaterialButton
import kotlin.concurrent.thread

class MainActivity : AppCompatActivity() {

    private val handler = Handler(Looper.getMainLooper())
    private val channelKeys = listOf("stereo", "mono", "left", "right", "surround", "subwoofer")
    private val channelNames = listOf(
        "Stereo (L + R)",
        "Mono (Center)",
        "Left Channel",
        "Right Channel",
        "Surround (L - R)",
        "Subwoofer (<120 Hz)"
    )

    private lateinit var ipInput: EditText
    private lateinit var portInput: EditText
    private lateinit var nameInput: EditText
    private lateinit var connectBtn: MaterialButton
    private lateinit var statusBadge: TextView
    private lateinit var statusText: TextView
    private lateinit var levelMeter: ProgressBar
    private lateinit var volSeek: SeekBar
    private lateinit var volLabel: TextView
    private lateinit var muteBtn: MaterialButton
    private lateinit var delaySeek: SeekBar
    private lateinit var delayLabel: TextView
    private lateinit var channelSpinner: Spinner
    private lateinit var bassSeek: SeekBar
    private lateinit var bassLabel: TextView
    private lateinit var midSeek: SeekBar
    private lateinit var midLabel: TextView
    private lateinit var trebleSeek: SeekBar
    private lateinit var trebleLabel: TextView

    private val meterRunnable = object : Runnable {
        override fun run() {
            val pct = (SoundSyncService.engine.peakLevel * 115f).toInt().coerceIn(0, 100)
            levelMeter.progress = if (SoundSyncService.isConnected) pct else 0
            handler.postDelayed(this, 50)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            ActivityCompat.requestPermissions(this, arrayOf(Manifest.permission.POST_NOTIFICATIONS), 101)
        }

        ipInput = findViewById(R.id.ipInput)
        portInput = findViewById(R.id.portInput)
        nameInput = findViewById(R.id.nameInput)
        connectBtn = findViewById(R.id.connectBtn)
        statusBadge = findViewById(R.id.statusBadge)
        statusText = findViewById(R.id.statusText)
        levelMeter = findViewById(R.id.levelMeter)
        volSeek = findViewById(R.id.volSeek)
        volLabel = findViewById(R.id.volLabel)
        muteBtn = findViewById(R.id.muteBtn)
        delaySeek = findViewById(R.id.delaySeek)
        delayLabel = findViewById(R.id.delayLabel)
        channelSpinner = findViewById(R.id.channelSpinner)
        bassSeek = findViewById(R.id.bassSeek)
        bassLabel = findViewById(R.id.bassLabel)
        midSeek = findViewById(R.id.midSeek)
        midLabel = findViewById(R.id.midLabel)
        trebleSeek = findViewById(R.id.trebleSeek)
        trebleLabel = findViewById(R.id.trebleLabel)

        setupSpinner()
        loadPrefs()
        setupListeners()

        SoundSyncService.onStatusChanged = { connected, msg ->
            runOnUiThread { renderConnectionState(connected, msg) }
        }
        renderConnectionState(SoundSyncService.isConnected, SoundSyncService.statusMessage)

        // Quiet background update check on launch
        checkUpdates(silentIfUpToDate = true)
    }

    override fun onResume() {
        super.onResume()
        handler.post(meterRunnable)
        renderConnectionState(SoundSyncService.isConnected, SoundSyncService.statusMessage)
    }

    override fun onPause() {
        super.onPause()
        handler.removeCallbacks(meterRunnable)
    }

    private fun setupSpinner() {
        val adapter = object : ArrayAdapter<String>(this, android.R.layout.simple_spinner_item, channelNames) {
            override fun getView(position: Int, convertView: View?, parent: ViewGroup): View {
                val tv = super.getView(position, convertView, parent) as TextView
                tv.setTextColor(Color.parseColor("#F8FAFC"))
                tv.textSize = 14f
                return tv
            }
            override fun getDropDownView(position: Int, convertView: View?, parent: ViewGroup): View {
                val tv = super.getDropDownView(position, convertView, parent) as TextView
                tv.setTextColor(Color.parseColor("#F8FAFC"))
                tv.setBackgroundColor(Color.parseColor("#121621"))
                tv.setPadding(24, 24, 24, 24)
                return tv
            }
        }
        channelSpinner.adapter = adapter
    }

    private fun loadPrefs() {
        val prefs = getSharedPreferences("soundsync_prefs", Context.MODE_PRIVATE)
        ipInput.setText(prefs.getString("ip", ""))
        portInput.setText(prefs.getInt("port", 8765).toString())
        nameInput.setText(prefs.getString("name", Build.MODEL ?: "Android Speaker"))

        val vol = prefs.getInt("vol", 100)
        volSeek.progress = vol
        volLabel.text = "$vol%"
        SoundSyncService.engine.volume = vol / 100f

        val delay = prefs.getInt("delay", 0)
        delaySeek.progress = delay
        delayLabel.text = "$delay ms"
        SoundSyncService.engine.delayMs = delay

        val chIdx = channelKeys.indexOf(prefs.getString("channel", "stereo")).coerceAtLeast(0)
        channelSpinner.setSelection(chIdx)
        SoundSyncService.engine.channelMode = channelKeys[chIdx]

        val bass = prefs.getInt("bass", 0)
        val mid = prefs.getInt("mid", 0)
        val treble = prefs.getInt("treble", 0)
        bassSeek.progress = bass + 12
        midSeek.progress = mid + 12
        trebleSeek.progress = treble + 12
        updateEqLabelsAndEngine(bass, mid, treble)
    }

    private fun savePrefs() {
        getSharedPreferences("soundsync_prefs", Context.MODE_PRIVATE).edit()
            .putString("ip", ipInput.text.toString().trim())
            .putInt("port", portInput.text.toString().toIntOrNull() ?: 8765)
            .putString("name", nameInput.text.toString().trim())
            .putInt("vol", volSeek.progress)
            .putInt("delay", delaySeek.progress)
            .putString("channel", channelKeys[channelSpinner.selectedItemPosition])
            .putInt("bass", bassSeek.progress - 12)
            .putInt("mid", midSeek.progress - 12)
            .putInt("treble", trebleSeek.progress - 12)
            .apply()
    }

    private fun setupListeners() {
        connectBtn.setOnClickListener {
            if (SoundSyncService.isConnected) {
                val stopIntent = Intent(this, SoundSyncService::class.java).apply {
                    action = SoundSyncService.ACTION_STOP
                }
                startService(stopIntent)
            } else {
                val ip = ipInput.text.toString().trim()
                if (ip.isEmpty()) {
                    statusText.text = "Please enter your PC's IP address (e.g. 192.168.1.50)."
                    return@setOnClickListener
                }
                val port = portInput.text.toString().toIntOrNull() ?: 8765
                val name = nameInput.text.toString().trim()
                savePrefs()
                val startIntent = Intent(this, SoundSyncService::class.java).apply {
                    action = SoundSyncService.ACTION_START
                    putExtra(SoundSyncService.EXTRA_IP, ip)
                    putExtra(SoundSyncService.EXTRA_PORT, port)
                    putExtra(SoundSyncService.EXTRA_NAME, name)
                }
                ContextCompat.startForegroundService(this, startIntent)
            }
        }

        findViewById<MaterialButton>(R.id.updatesBtn).setOnClickListener {
            checkUpdates(silentIfUpToDate = false)
        }

        findViewById<MaterialButton>(R.id.prevBtn).setOnClickListener { SoundSyncService.sendMediaAction("prev") }
        findViewById<MaterialButton>(R.id.playPauseBtn).setOnClickListener { SoundSyncService.sendMediaAction("playpause") }
        findViewById<MaterialButton>(R.id.nextBtn).setOnClickListener { SoundSyncService.sendMediaAction("next") }

        volSeek.setOnSeekBarChangeListener(simpleSeekListener { p ->
            volLabel.text = "$p%"
            SoundSyncService.engine.volume = p / 100f
            savePrefs()
        })

        muteBtn.setOnClickListener {
            val muted = !SoundSyncService.engine.isMuted
            SoundSyncService.engine.isMuted = muted
            muteBtn.text = if (muted) "Muted" else "Mute"
            muteBtn.backgroundTintList = ColorStateList.valueOf(
                Color.parseColor(if (muted) "#F43F5E" else "#1A2030")
            )
        }

        delaySeek.setOnSeekBarChangeListener(simpleSeekListener { p ->
            delayLabel.text = "$p ms"
            SoundSyncService.engine.applyDelayImmediate(p)
            savePrefs()
        })

        findViewById<MaterialButton>(R.id.delayMinusBtn).setOnClickListener {
            val next = (delaySeek.progress - 5).coerceAtLeast(0)
            delaySeek.progress = next
            delayLabel.text = "$next ms"
            SoundSyncService.engine.applyDelayImmediate(next)
            savePrefs()
        }

        findViewById<MaterialButton>(R.id.delayPlusBtn).setOnClickListener {
            val next = (delaySeek.progress + 5).coerceAtMost(500)
            delaySeek.progress = next
            delayLabel.text = "$next ms"
            SoundSyncService.engine.applyDelayImmediate(next)
            savePrefs()
        }

        channelSpinner.onItemSelectedListener = object : AdapterView.OnItemSelectedListener {
            override fun onItemSelected(parent: AdapterView<*>?, view: View?, pos: Int, id: Long) {
                SoundSyncService.engine.channelMode = channelKeys[pos]
                savePrefs()
            }
            override fun onNothingSelected(parent: AdapterView<*>?) {}
        }

        val eqListener = simpleSeekListener {
            updateEqLabelsAndEngine(bassSeek.progress - 12, midSeek.progress - 12, trebleSeek.progress - 12)
            savePrefs()
        }
        bassSeek.setOnSeekBarChangeListener(eqListener)
        midSeek.setOnSeekBarChangeListener(eqListener)
        trebleSeek.setOnSeekBarChangeListener(eqListener)

        findViewById<MaterialButton>(R.id.presetFlat).setOnClickListener { applyEqPreset(0, 0, 0) }
        findViewById<MaterialButton>(R.id.presetBass).setOnClickListener { applyEqPreset(7, 0, 2) }
        findViewById<MaterialButton>(R.id.presetSurround).setOnClickListener { applyEqPreset(5, -1, 5) }
        findViewById<MaterialButton>(R.id.presetVocals).setOnClickListener { applyEqPreset(-2, 5, 3) }
        findViewById<MaterialButton>(R.id.presetParty).setOnClickListener { applyEqPreset(6, -1, 6) }
    }

    private fun applyEqPreset(bass: Int, mid: Int, treble: Int) {
        bassSeek.progress = bass + 12
        midSeek.progress = mid + 12
        trebleSeek.progress = treble + 12
        updateEqLabelsAndEngine(bass, mid, treble)
        savePrefs()
    }

    private fun updateEqLabelsAndEngine(bass: Int, mid: Int, treble: Int) {
        bassLabel.text = "${if (bass > 0) "+" else ""}$bass dB"
        midLabel.text = "${if (mid > 0) "+" else ""}$mid dB"
        trebleLabel.text = "${if (treble > 0) "+" else ""}$treble dB"
        SoundSyncService.engine.updateEq(bass.toDouble(), mid.toDouble(), treble.toDouble())
    }

    private fun renderConnectionState(connected: Boolean, msg: String) {
        statusText.text = msg
        connectBtn.text = if (connected) "Disconnect" else "Connect & Play"
        connectBtn.backgroundTintList = ColorStateList.valueOf(
            Color.parseColor(if (connected) "#F43F5E" else "#6366F1")
        )
        statusBadge.text = if (connected) "LIVE WI-FI" else "OFFLINE"
        statusBadge.setTextColor(Color.parseColor(if (connected) "#10B981" else "#94A3B8"))
    }

    private fun checkUpdates(silentIfUpToDate: Boolean) {
        if (!silentIfUpToDate) statusText.text = "Checking GitHub for updates..."
        thread {
            val res = UpdateChecker.checkForUpdate()
            runOnUiThread {
                if (!res.success) {
                    if (!silentIfUpToDate) Toast.makeText(this, res.message, Toast.LENGTH_LONG).show()
                    return@runOnUiThread
                }
                if (!res.updateAvailable) {
                    if (!silentIfUpToDate) Toast.makeText(this, res.message, Toast.LENGTH_SHORT).show()
                    return@runOnUiThread
                }

                val body = buildString {
                    append("Current: v${res.currentVersion}\nLatest: v${res.latestVersion}\n\n")
                    if (res.releaseNotes.isNotBlank()) append("${res.releaseNotes}\n\n")
                    append(if (res.apkDownloadUrl != null) "Download and install the new APK now?" else "Open GitHub Releases page?")
                }

                AlertDialog.Builder(this)
                    .setTitle("SoundSync Update Available")
                    .setMessage(body)
                    .setPositiveButton("Update") { _, _ ->
                        if (res.apkDownloadUrl != null) {
                            statusText.text = "Downloading SoundSync v${res.latestVersion}..."
                            thread {
                                try {
                                    UpdateChecker.downloadAndInstallApk(this, res.apkDownloadUrl, res.latestVersion)
                                } catch (e: Exception) {
                                    runOnUiThread {
                                        Toast.makeText(this, "Download failed: ${e.message}", Toast.LENGTH_LONG).show()
                                    }
                                }
                            }
                        } else {
                            startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(res.releaseUrl)))
                        }
                    }
                    .setNegativeButton("Later", null)
                    .show()
            }
        }
    }

    private fun simpleSeekListener(onChange: (Int) -> Unit) = object : SeekBar.OnSeekBarChangeListener {
        override fun onProgressChanged(seekBar: SeekBar?, progress: Int, fromUser: Boolean) {
            if (fromUser) onChange(progress)
        }
        override fun onStartTrackingTouch(seekBar: SeekBar?) {}
        override fun onStopTrackingTouch(seekBar: SeekBar?) {}
    }
}
