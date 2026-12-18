# vr-t3code-controller

Control [T3 Code](https://github.com/pingdotgg/t3code) from your wrist in SteamVR.

| Thread overview | Approval prompt |
| --- | --- |
| ![Wrist overlay showing active threads, done notification bar, and the thread drawer](docs/preview.png) | ![Approval prompt open in the wrist overlay drawer](docs/preview-override.png) |

## What it does

- Displays your T3 Code threads, provider logos, timers, and usage limits on your wrist.
- Places threads waiting for input at the front and moves finished threads to the back.
- Stacks up to three notifications above the bar for approvals, agent questions, and finished threads, with buttons to open a prompt, settle a finished thread, or dismiss a notice without changing thread state.
- Opens a thread drawer to read replies, stop a run, settle a thread, or reply by voice.
- Handles approvals, agent questions, and new threads inside VR.
- Mutes your VRChat microphone over OSC while you dictate.

## Install

1. Download the Windows setup installer from [Releases](https://github.com/shadowlilac-oss/vr-t3code-controller/releases/latest).
2. Run the installer. You can check the box to register SteamVR auto-launch during setup.
3. Open VR Wrist Controller from the Start Menu.

## Setup

The app opens a desktop settings window and stays in the Windows system tray. Pick your options and click Save and apply:

- In T3 Code, open Settings, then Sharing & access, click Create link (Standard), and paste the pairing link or code into VR Wrist Controller.
- Pick your microphone device.
- Choose how VRChat microphone muting behaves over OSC.
- Pick your left or right wrist, set overlay opacity, enable SteamVR auto-launch, or open a desktop preview window.

All thread data and voice transcription come from your T3 Code server. You need no separate speech model.

## Requirements

- Windows x64
- SteamVR
- A running T3 Code server

## Building from source

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows x64, then run the tests and publish a self-contained binary:

```powershell
dotnet test VrT3CodeController.sln -c Release

dotnet publish src/VrT3Code.App/VrT3Code.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true `
  -o publish/win-x64
```

Copy `publish/win-x64/VrT3CodeController.exe` to `VrT3CodeController-Setup.exe` or run it with `--install` to launch the Windows setup window.

## License

This project uses the [MIT License](LICENSE).
