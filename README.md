# vr-t3code-controller

`VrT3CodeController` is a SteamVR wrist overlay for [T3 Code](https://github.com/pingdotgg/t3code). Look at your wrist in VR to monitor threads, answer prompts, stop runs, or dictate messages.

![SteamVR wrist overlay showing active threads and the live thread drawer](docs/preview.png)

The app gets thread data and voice transcription from your T3 Code server. You need no provider API keys and no local speech model.

## What it does

- **Wrist bar.** The top panel shows your threads, status timers, and usage limits when you look at your wrist.
- **Thread drawer.** Tap a thread to read replies, stop the turn, or dictate a message.
- **Input prompts.** Approvals and agent questions open in the drawer in arrival order.
- **New threads.** Tap `+` to start a thread by voice.
- **VRChat mute.** The app mutes your VRChat microphone over OSC while you record.

![Approval prompt overriding the wrist overlay drawer in SteamVR](docs/preview-override.png)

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
