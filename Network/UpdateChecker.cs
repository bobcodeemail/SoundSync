using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;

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
    private static readonly string LatestReleaseWebUrl =
        $"https://github.com/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = true };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) SoundSync");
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
            // Uses GitHub's public web redirect (/releases/latest -> /releases/tag/vX.Y.Z)
            // which has NO GitHub REST API 60/hr rate limit (never returns HTTP 403).
            using var req = new HttpRequestMessage(HttpMethod.Head, LatestReleaseWebUrl);
            using var resp = await Http.SendAsync(req);

            string finalUrl = resp.RequestMessage?.RequestUri?.ToString() ?? LatestReleaseWebUrl;
            const string tagMarker = "/releases/tag/";
            int idx = finalUrl.IndexOf(tagMarker, StringComparison.OrdinalIgnoreCase);

            if (idx < 0)
            {
                return new UpdateCheckResult
                {
                    Success = true,
                    IsUpdateAvailable = false,
                    CurrentVersion = currentStr,
                    LatestVersion = currentStr,
                    ReleaseUrl = LatestReleaseWebUrl,
                    Message = $"You're on v{currentStr} (no newer GitHub release found)."
                };
            }

            string rawTag = finalUrl[(idx + tagMarker.Length)..].Split('?', '#')[0].Trim();
            string cleanTag = rawTag.TrimStart('v', 'V');

            bool parsed = Version.TryParse(cleanTag, out var latest);
            if (!parsed || latest == null) latest = current;
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));

            bool hasUpdate = latest > current;
            string latestStr = $"{latest.Major}.{latest.Minor}.{latest.Build}";
            string exeUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/download/{rawTag}/SoundSync.exe";

            return new UpdateCheckResult
            {
                Success = true,
                IsUpdateAvailable = hasUpdate,
                CurrentVersion = currentStr,
                LatestVersion = latestStr,
                ReleaseUrl = finalUrl,
                ExeDownloadUrl = exeUrl,
                ReleaseNotes = $"Release {rawTag} is ready on GitHub.",
                Message = hasUpdate
                    ? $"Update available: v{latestStr} (current: v{currentStr})"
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
