using System.IO;
using System.Text.Json;

namespace SoundSync.Models;

public class SpeakerProfile
{
    public string DeviceId { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public float Volume { get; set; } = 1.0f;
    public bool IsMuted { get; set; }
    public int DelayMs { get; set; }
    public float Pan { get; set; } // -1.0 Left .. 0.0 Center .. +1.0 Right
    public ChannelMode ChannelMode { get; set; } = ChannelMode.Stereo;
}

public class MasterEqSettings
{
    public bool Enabled { get; set; } = true;
    public double Band60Hz { get; set; }
    public double Band230Hz { get; set; }
    public double Band910Hz { get; set; }
    public double Band3600Hz { get; set; }
    public double Band12000Hz { get; set; }
    public double StereoWidthPercent { get; set; } = 100.0;
    public double MasterVolumePercent { get; set; } = 100.0;
}

public class AppSettings
{
    public string? LastSourceDeviceId { get; set; }
    public MasterEqSettings MasterEq { get; set; } = new();
    public Dictionary<string, SpeakerProfile> Speakers { get; set; } = new();
}

public static class SettingsManager
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SoundSync");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
        }
        catch
        {
            // Fall back to defaults if settings file is corrupted
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore write errors
        }
    }
}
