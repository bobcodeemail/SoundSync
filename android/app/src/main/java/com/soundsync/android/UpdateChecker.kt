package com.soundsync.android

import android.content.Context
import android.content.Intent
import androidx.core.content.FileProvider
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.util.concurrent.TimeUnit

data class UpdateResult(
    val success: Boolean,
    val updateAvailable: Boolean,
    val currentVersion: String,
    val latestVersion: String,
    val apkDownloadUrl: String?,
    val releaseUrl: String,
    val releaseNotes: String,
    val message: String
)

object UpdateChecker {
    private const val REPO_OWNER = "bobcodeemail"
    private const val REPO_NAME = "SoundSync"
    private const val LATEST_WEB_URL = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/latest"

    private val client = OkHttpClient.Builder()
        .followRedirects(true)
        .followSslRedirects(true)
        .connectTimeout(10, TimeUnit.SECONDS)
        .readTimeout(30, TimeUnit.SECONDS)
        .build()

    fun checkForUpdate(): UpdateResult {
        val current = BuildConfig.VERSION_NAME
        return try {
            // Uses GitHub's public web redirect (/releases/latest -> /releases/tag/vX.Y.Z)
            // so it NEVER hits api.github.com's 60/hr HTTP 403 rate limit!
            val req = Request.Builder()
                .url(LATEST_WEB_URL)
                .head()
                .header("User-Agent", "Mozilla/5.0 (Android) SoundSync/$current")
                .build()

            client.newCall(req).execute().use { resp ->
                val finalUrl = resp.request.url.toString()
                val marker = "/releases/tag/"
                val idx = finalUrl.indexOf(marker, ignoreCase = true)

                if (idx < 0) {
                    return UpdateResult(
                        true, false, current, current, null, LATEST_WEB_URL, "",
                        "You're on v$current (no newer GitHub release found)."
                    )
                }

                val rawTag = finalUrl.substring(idx + marker.length).substringBefore('?').substringBefore('#').trim()
                val cleanTag = rawTag.removePrefix("v").removePrefix("V")
                val apkUrl = "https://github.com/$REPO_OWNER/$REPO_NAME/releases/download/$rawTag/SoundSync.apk"
                val newer = isVersionNewer(cleanTag, current)

                UpdateResult(
                    success = true,
                    updateAvailable = newer,
                    currentVersion = current,
                    latestVersion = cleanTag,
                    apkDownloadUrl = apkUrl,
                    releaseUrl = finalUrl,
                    releaseNotes = "Release $rawTag is ready on GitHub.",
                    message = if (newer) "Update available: v$cleanTag (current: v$current)" else "SoundSync is up to date (v$current)."
                )
            }
        } catch (e: Exception) {
            UpdateResult(
                false, false, current, current, null, LATEST_WEB_URL, "",
                "Update check failed: ${e.message}"
            )
        }
    }

    fun downloadAndInstallApk(context: Context, apkUrl: String, version: String) {
        val req = Request.Builder()
            .url(apkUrl)
            .header("User-Agent", "Mozilla/5.0 (Android) SoundSync/${BuildConfig.VERSION_NAME}")
            .build()

        val apkFile = File(context.cacheDir, "SoundSync_v$version.apk")
        client.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) throw RuntimeException("Download failed (HTTP ${resp.code})")
            resp.body?.byteStream()?.use { input ->
                apkFile.outputStream().use { output -> input.copyTo(output) }
            }
        }

        val uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", apkFile)
        val installIntent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(installIntent)
    }

    private fun isVersionNewer(latest: String, current: String): Boolean {
        val l = latest.split(".").map { it.toIntOrNull() ?: 0 }
        val c = current.split(".").map { it.toIntOrNull() ?: 0 }
        val len = maxOf(l.size, c.size)
        for (i in 0 until len) {
            val lv = l.getOrElse(i) { 0 }
            val cv = c.getOrElse(i) { 0 }
            if (lv != cv) return lv > cv
        }
        return false
    }
}
