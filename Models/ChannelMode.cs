namespace SoundSync.Models;

public enum ChannelMode
{
    Stereo = 0,
    Mono = 1,
    LeftOnly = 2,
    RightOnly = 3,
    SurroundAmbient = 4,
    Subwoofer = 5
}

public static class ChannelModeExtensions
{
    public static string ToDisplayName(this ChannelMode mode) => mode switch
    {
        ChannelMode.Stereo => "Stereo (L + R)",
        ChannelMode.Mono => "Mono (Center)",
        ChannelMode.LeftOnly => "Left Channel",
        ChannelMode.RightOnly => "Right Channel",
        ChannelMode.SurroundAmbient => "Surround (L - R)",
        ChannelMode.Subwoofer => "Subwoofer (<120 Hz)",
        _ => "Stereo (L + R)"
    };
}
