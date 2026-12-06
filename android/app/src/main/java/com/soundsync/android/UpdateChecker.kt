package com.soundsync.android

import android.content.Context
import android.content.Intent
import androidx.core.content.FileProvider
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONObject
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
    private const val API_URL = "https://api.github.com/repos/$REPO_OWNER/$REPO_NAME/releases/latest"

    private val client = OkHttpClient.Builder()
        .connectTimeout(10, TimeUnit.SECONDS)
        .readTimeout(25, TimeUnit.SECONDS)
        .build()

    fun checkForUpdate(): UpdateResult {
        val current = BuildConfig.VERSION_NAME
        return try {
            val req = Request.Builder()
                .url(API_URL)
                .header("User-Agent", "SoundSync-Android/$current")
                .header("Accept", "application/vnd.github+json")
                .build()

            client.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) {
                    return UpdateResult(
                        false, false, current, current, null,
                        "https://github.com/$REPO_OWNER/$REPO_NAME/releases", "",
                        "Update check failed (HTTP ${resp.code})."
                    )
                }

                val root = JSONObject(resp.body?.string().orEmpty())
                val tag = root.optString("tag_name", "v$current").trim().removePrefix("v").removePrefix("V")
                val htmlUrl = root.optString("html_url", "https://github.com/$REPO_OWNER/$REPO_NAME/releases")
                val notes = root.optString("body", "")

                var apkUrl: String? = null
                val assets = root.optJSONArray("assets")
                if (assets != null) {
                    for (i in 0 until assets.length()) {
                        val a = assets.getJSONObject(i)
                        val name = a.optString("name", "")
                        if (name.endsWith(".apk", ignoreCase = true)) {
                            apkUrl = a.optString("browser_download_url", null)
                            break
                        }
                    }
                }

                val newer = isVersionNewer(tag, current)
                UpdateResult(
                    success = true,
                    updateAvailable = newer,
                    currentVersion = current,
                    latestVersion = tag,
                    apkDownloadUrl = apkUrl,
                    releaseUrl = htmlUrl,
                    releaseNotes = notes,
                    message = if (newer) "Update available: v$tag (current: v$current)" else "SoundSync is up to date (v$current)."
                )
            }
        } catch (e: Exception) {
            UpdateResult(
                false, false, current, current, null,
                "https://github.com/$REPO_OWNER/$REPO_NAME/releases", "",
                "Update check failed: ${e.message}"
            )
        }
    }

    fun downloadAndInstallApk(context: Context, apkUrl: String, version: String) {
        val req = Request.Builder()
            .url(apkUrl)
            .header("User-Agent", "SoundSync-Android/${BuildConfig.VERSION_NAME}")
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
