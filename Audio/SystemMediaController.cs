using System.Runtime.InteropServices;

namespace SoundSync.Audio;

/// <summary>
/// Sends global Windows media transport keys (Previous, Play/Pause, Next)
/// so SoundSync can control Spotify, YouTube, browsers, VLC, etc. from the app or over Wi-Fi.
/// </summary>
public static class SystemMediaController
{
    private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
    private const byte VK_MEDIA_PREV_TRACK = 0xB1;
    private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public static void PreviousTrack() => SendKey(VK_MEDIA_PREV_TRACK);
    public static void PlayPause() => SendKey(VK_MEDIA_PLAY_PAUSE);
    public static void NextTrack() => SendKey(VK_MEDIA_NEXT_TRACK);

    private static void SendKey(byte vk)
    {
        try
        {
            keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch
        {
            // Ignore input errors
        }
    }
}
