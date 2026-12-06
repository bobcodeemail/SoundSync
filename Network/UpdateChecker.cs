using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace SoundSync.Network;

public sealed class UpdateCheckResult
{
    public bool Success { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public string CurrentVersion { get; init; } = "1.0.0";
    public string LatestVersion { get; init; } = "1.0.0";
    public string ReleaseUrl { get; init; } = string.Empty;
    public string? ExeDownloadUrl { get; init; }
    public string ReleaseNotes { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

public static class UpdateChecker
{
    public const string RepoOwner = "bobcodeemail";
    public const string RepoName = "SoundSync";
    private static readonly string LatestReleaseApiUrl =
        $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SoundSync-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version GetCurrentVersion()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        return v == null ? new Version(1, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync()
    {
        var current = GetCurrentVersion();
        string currentStr = $"{current.Major}.{current.Minor}.{current.Build}";

        try
        {
            using var resp = await Http.GetAsync(LatestReleaseApiUrl);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult
                {
                    Success = true,
                    IsUpdateAvailable = false,
                    CurrentVersion = currentStr,
                    LatestVersion = currentStr,
                    Message = $"You're on v{currentStr} (no GitHub releases published yet)."
                };
            }

            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "v1.0.0") : "v1.0.0";
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl)
                ? (urlEl.GetString() ?? $"https://github.com/{RepoOwner}/{RepoName}/releases")
                : $"https://github.com/{RepoOwner}/{RepoName}/releases";
            string notes = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";

            string? exeUrl = null;
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        asset.TryGetProperty("browser_download_url", out var dEl))
                    {
                        exeUrl = dEl.GetString();
                        break;
                    }
                }
            }

            string cleanTag = tag.Trim().TrimStart('v', 'V');
            bool parsed = Version.TryParse(cleanTag, out var latest);
            if (!parsed || latest == null) latest = current;
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));

            bool hasUpdate = latest > current;
            return new UpdateCheckResult
            {
                Success = true,
                IsUpdateAvailable = hasUpdate,
                CurrentVersion = currentStr,
                LatestVersion = $"{latest.Major}.{latest.Minor}.{latest.Build}",
                ReleaseUrl = htmlUrl,
                ExeDownloadUrl = exeUrl,
                ReleaseNotes = notes,
                Message = hasUpdate
                    ? $"Update available: v{latest.Major}.{latest.Minor}.{latest.Build} (current: v{currentStr})"
                    : $"SoundSync is up to date (v{currentStr})."
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentStr,
                Message = $"Update check failed: {ex.Message}"
            };
        }
    }

    /// <summary>
    /// Downloads the new SoundSync.exe next to the current executable as SoundSync_vX.Y.Z.exe and launches it.
    /// </summary>
    public static async Task<string> DownloadAndLaunchUpdateAsync(string downloadUrl, string version)
    {
        string currentDir = AppContext.BaseDirectory;
        string targetPath = Path.Combine(currentDir, $"SoundSync_v{version}.exe");

        using var resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();

        await using (var src = await resp.Content.ReadAsStreamAsync())
        await using (var dst = File.Create(targetPath))
        {
            await src.CopyToAsync(dst);
        }

        Process.Start(new ProcessStartInfo(targetPath) { UseShellExecute = true });
        return targetPath;
    }
}
