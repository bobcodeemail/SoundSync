# SoundSync

Multi-speaker pseudo-surround audio router, 5-band Graphic EQ, and Wi-Fi Web Streamer for Windows.

## Features
- **Multi-speaker WASAPI routing**: Stream system audio to multiple local Bluetooth/wired speakers simultaneously with per-speaker sync delay (`0–500 ms`), L/R balance, volume/mute, and channel modes (`Stereo`, `Mono`, `Left`, `Right`, `Surround L-R`, `Subwoofer <120 Hz`).
- **Built-in Wi-Fi Web Streamer**: Stream uncompressed 16-bit stereo audio over local Wi-Fi to phones, tablets, or laptops paired to separate Bluetooth speakers (zero Bluetooth radio contention).
- **Master 5-Band Graphic EQ & Spatializer**: Real-time biquad EQ (`60 Hz` – `12 kHz`), one-click presets, and Mid/Side Stereo Width control.
- **Media Remote**: Previous / Play-Pause / Next controls in both the desktop app and the mobile web player.
- **Built-in Update Checker**: Checks GitHub Releases for newer versions of `SoundSync.exe`.

## Building
Requires .NET 10 SDK on Windows:
```powershell
dotnet publish SoundSync.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```
