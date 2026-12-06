using NAudio.CoreAudioApi;

namespace SoundSync.Audio;

public class AudioDeviceInfo
{
    public string Id { get; init; } = string.Empty;
    public string FriendlyName { get; init; } = string.Empty;
    public string DeviceFriendlyName { get; init; } = string.Empty;
    public bool IsDefault { get; init; }
    public bool IsBluetooth { get; init; }
    public int SampleRate { get; init; }
    public int Channels { get; init; }

    public bool IsHandsFree =>
        FriendlyName.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase) ||
        SampleRate <= 16000;

    public string BadgeText => IsHandsFree
        ? "Hands-Free (Low Quality)"
        : (IsBluetooth ? "Bluetooth" : "Wired / Local");

    public override string ToString() => IsDefault ? $"{FriendlyName} (Default)" : FriendlyName;
}

public static class AudioDeviceDiscovery
{
    // PKEY_Device_EnumeratorName = {a45c254e-df1c-4efd-8020-67d146a850e0}, 24
    private static readonly PropertyKey PKeyEnumeratorName =
        new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);

    public static List<AudioDeviceInfo> GetActiveRenderDevices()
    {
        var results = new List<AudioDeviceInfo>();
        using var enumerator = new MMDeviceEnumerator();

        string? defaultId = null;
        try
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            defaultId = defaultDevice.ID;
        }
        catch
        {
            // No default audio endpoint available
        }

        var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        foreach (var device in devices)
        {
            using (device)
            {
                bool isBluetooth = DetectBluetooth(device);
                int sampleRate = 48000;
                int channels = 2;

                try
                {
                    var mix = device.AudioClient.MixFormat;
                    sampleRate = mix.SampleRate;
                    channels = mix.Channels;
                }
                catch
                {
                    // Fallback to standard 48kHz stereo
                }

                results.Add(new AudioDeviceInfo
                {
                    Id = device.ID,
                    FriendlyName = device.FriendlyName,
                    DeviceFriendlyName = device.DeviceFriendlyName,
                    IsDefault = string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase),
                    IsBluetooth = isBluetooth,
                    SampleRate = sampleRate,
                    Channels = channels
                });
            }
        }

        // Sort: Bluetooth devices first, then default, then alphabetical
        return results
            .OrderByDescending(d => d.IsBluetooth)
            .ThenByDescending(d => d.IsDefault)
            .ThenBy(d => d.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool DetectBluetooth(MMDevice device)
    {
        try
        {
            if (device.Properties.Contains(PKeyEnumeratorName))
            {
                var enumVal = device.Properties[PKeyEnumeratorName].Value?.ToString();
                if (!string.IsNullOrEmpty(enumVal) &&
                    (enumVal.Contains("BTH", StringComparison.OrdinalIgnoreCase) ||
                     enumVal.Contains("BLUETOOTH", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Ignore property access errors
        }

        string name = device.FriendlyName ?? string.Empty;
        string devName = device.DeviceFriendlyName ?? string.Empty;

        return name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
               devName.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Stereo", StringComparison.OrdinalIgnoreCase) &&
               (name.Contains("BT", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("JBL", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Sony", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Bose", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Anker", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Soundcore", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("UE ", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Marshall", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("AirPods", StringComparison.OrdinalIgnoreCase));
    }
}
