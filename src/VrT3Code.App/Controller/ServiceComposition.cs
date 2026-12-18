using VrT3Code.App.Configuration;
using VrT3Code.Audio.Capture;
using VrT3Code.Audio.Osc;
using VrT3Code.Domain.Ports;
using VrT3Code.Protocol.Auth;
using VrT3Code.Protocol.Demo;
using VrT3Code.Protocol.Orchestration;
using VrT3Code.Protocol.Voice;
using VrT3Code.VrRuntime.Desktop;
using VrT3Code.VrRuntime.OpenVr;

namespace VrT3Code.App.Controller;

/// <summary>
/// Composition root wiring Domain, Protocol (Live T3 Code or Demo), Audio (WASAPI + VRChat OSC),
/// and VrRuntime (SteamVR OpenVR or Desktop Preview fallback).
/// </summary>
public static class ServiceComposition
{
    public static OverlayApplicationLoop CreateApplication(AppConfig config)
    {
        IT3Backend backend;
        IVoiceInputClient voiceClient;

        if (config.DemoMode)
        {
            backend = new DemoT3Backend();
            voiceClient = new DemoVoiceSimulator();
        }
        else
        {
            var connConfig = new T3ConnectionConfig(
                new Uri(config.ServerUrl, UriKind.Absolute),
                config.AccessToken,
                config.PairingToken);

            var authClient = new T3AuthClient(connConfig);
            var httpVoice = new T3CloudVoiceFallbackClient(authClient);
            backend = new T3LiveBackend(authClient, httpVoice);
            voiceClient = new T3VoiceStreamClient(authClient, httpVoice);
        }

        IMicrophoneCapture mic = new WasapiMicCapture();
        IVrcMuteBridge oscBridge = new VrcOscMuteBridge(config.Voice.ToOscConfig());
        var voiceCoordinator = new VoicePipelineCoordinator(mic, voiceClient, oscBridge, config.Voice.SampleRateHz);

        IOverlayRuntimeHost host = ResolveRuntimeHost(config);
        return new OverlayApplicationLoop(backend, voiceCoordinator, host, config.ResolveLimitsMode());
    }

    private static IOverlayRuntimeHost ResolveRuntimeHost(AppConfig config)
    {
        if (config.DesktopPreview)
        {
            string title = config.DemoMode
                ? "T3 Code VR Wrist Controller, Desktop Demo"
                : "T3 Code VR Wrist Controller, Desktop Preview";
            return new DesktopPreviewHost(title);
        }

        // Probe SteamVR availability; fall back cleanly to Desktop Preview if SteamVR isn't running.
        if (OpenVrOverlayHost.TryInitializeOpenVr(out string? vrError))
        {
            Valve.VR.OpenVR.Shutdown();
            return new OpenVrOverlayHost(new OpenVrHostOptions(
                Hand: config.Wrist.ResolveHand(),
                WidthMeters: config.Wrist.WidthMeters,
                Curvature: config.Wrist.Curvature,
                ShowDotThreshold: config.Wrist.ShowDotThreshold,
                HideDotThreshold: config.Wrist.HideDotThreshold));
        }

        Console.WriteLine($"[VrT3Code] SteamVR unavailable ({vrError}). Launching interactive Desktop Preview window.");
        string fallbackTitle = config.DemoMode
            ? "T3 Code VR Wrist Controller, Desktop Demo, SteamVR Offline"
            : "T3 Code VR Wrist Controller, Desktop Preview, SteamVR Offline";
        return new DesktopPreviewHost(fallbackTitle);
    }
}
