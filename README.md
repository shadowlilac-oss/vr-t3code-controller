# vr-t3code-controller

Control [T3 Code](https://github.com/pingdotgg/t3code) from your wrist in SteamVR.

| Thread overview | Approval prompt |
| --- | --- |
| ![Wrist overlay showing active threads and the live thread drawer](docs/preview.png) | ![Approval prompt open in the wrist overlay drawer](docs/preview-override.png) |

## Features

- See your threads, their status, and your usage limits at a glance.
- Open a thread to read replies, stop a run, or reply by voice.
- Answer approvals and agent questions without leaving VR.
- Start new threads by voice.
- Mute your VRChat microphone automatically while you dictate.

## Requirements

- Windows x64
- SteamVR
- A running T3 Code server

Thread data and voice transcription come from your T3 Code server. You need no provider API keys and no local speech model.

## Getting started

1. Download `VrT3CodeController.exe` or the portable `.zip` archive from [Releases](../../releases).
2. Start T3 Code and SteamVR.
3. Run `VrT3CodeController.exe`.

The app connects to `http://127.0.0.1:3773` by default. If SteamVR is closed, it opens in a desktop window. Use command-line flags to override settings:

```powershell
# Connect with an access token or pairing token
.\VrT3CodeController.exe --server http://127.0.0.1:3773 --token "<token>"
.\VrT3CodeController.exe --server http://127.0.0.1:3773 --pair "<pairing-token>"

# Run simulated threads in a desktop window without VR or a T3 Code server
.\VrT3CodeController.exe --demo --desktop

# Anchor to your right wrist
.\VrT3CodeController.exe --hand right

# Register auto-launch with SteamVR
.\VrT3CodeController.exe --register-manifest
```

## Configuration

Copy [`config/config.example.json`](config/config.example.json) to `config.json` next to `VrT3CodeController.exe` or in `%APPDATA%\VrT3CodeController\config.json` to save settings:

- `serverUrl`, `accessToken`, and `pairingToken` configure the T3 Code connection. The environment variables `T3_SERVER_URL`, `T3_ACCESS_TOKEN`, and `T3_PAIRING_TOKEN` override these values.
- `wrist.hand` accepts `"left"` or `"right"`. The remaining `wrist` fields set overlay size and glance thresholds.
- `voice.vrcOscMuteMode` accepts `"autoMuteWhileRecording"`, `"requireAlreadyMuted"`, or `"off"`.

Run `VrT3CodeController.exe --help` to list every command-line flag.

## Building from source

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows x64, then test and publish:

```powershell
dotnet test VrT3CodeController.sln -c Release

dotnet publish src/VrT3Code.App/VrT3Code.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:IncludeAllContentForSelfExtract=true `
  -o publish/win-x64
```

## License

This project uses the [MIT License](LICENSE).
