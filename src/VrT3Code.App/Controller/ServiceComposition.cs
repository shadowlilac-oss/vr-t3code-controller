using System.IO;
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

public enum OverlayHostPreference
{
    AutoSteamVrOrStandby = 0,
    DesktopPreview = 1,
    AutoSteamVrOrDesktop = 2,
}

/// <summary>
/// Composition root wiring Domain, Protocol (Live T3 Code or Demo), Audio (WASAPI + VRChat OSC),
/// and VrRuntime (SteamVR OpenVR, Desktop Preview, or Standby).
/// </summary>
public static class ServiceComposition
{
    public static OverlayApplicationLoop CreateApplication(
        AppConfig config,
        OverlayHostPreference hostPreference = OverlayHostPreference.AutoSteamVrOrDesktop,
        Action<string>? onAccessTokenExchanged = null)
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
            Uri serverUri = ParseServerUri(config.ServerUrl);
            var connConfig = new T3ConnectionConfig(
                serverUri,
                config.AccessToken,
                config.PairingToken);

            var authClient = new T3AuthClient(connConfig);
            if (onAccessTokenExchanged is not null)
            {
                authClient.AccessTokenExchanged += onAccessTokenExchanged;
            }

            var httpVoice = new T3CloudVoiceFallbackClient(authClient);
            backend = new T3LiveBackend(authClient, httpVoice);
            voiceClient = new T3VoiceStreamClient(authClient, httpVoice);
        }

        voiceClient.ConfigureProvider(
            Domain.Models.T3VoiceProviderKind.Environment,
            null);

        var mic = new WasapiMicCapture();
        if (!string.IsNullOrWhiteSpace(config.Voice.MicrophoneDeviceId))
        {
            mic.SelectDevice(config.Voice.MicrophoneDeviceId);
        }

        IVrcMuteBridge oscBridge = new VrcOscMuteBridge(config.Voice.ToOscConfig());
        var voiceCoordinator = new VoicePipelineCoordinator(mic, voiceClient, oscBridge, config.Voice.SampleRateHz);

        IOverlayRuntimeHost host = ResolveRuntimeHost(config, hostPreference);
        return new OverlayApplicationLoop(backend, voiceCoordinator, host, config.ResolveLimitsMode());
    }

    public static Uri ParseServerUri(string? rawUrl)
    {
        string trimmed = string.IsNullOrWhiteSpace(rawUrl) ? "http://127.0.0.1:3773" : rawUrl.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "http://" + trimmed;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed)
            ? parsed
            : new Uri("http://127.0.0.1:3773", UriKind.Absolute);
    }

    public static string ResolveManifestPath()
    {
        string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        string candidate = Path.Combine(exeDir, "app.vrmanifest");
        return File.Exists(candidate) ? candidate : Path.Combine(AppContext.BaseDirectory, "app.vrmanifest");
    }

    private static IOverlayRuntimeHost ResolveRuntimeHost(AppConfig config, OverlayHostPreference preference)
    {
        if (preference == OverlayHostPreference.DesktopPreview)
        {
            string title = config.DemoMode
                ? "VR Wrist Controller, Desktop Demo"
                : "VR Wrist Controller, Desktop Preview";
            return new DesktopPreviewHost(title);
        }

        if (OpenVrOverlayHost.TryInitializeOpenVr(out _))
        {
            Valve.VR.OpenVR.Shutdown();
            return new OpenVrOverlayHost(new OpenVrHostOptions(
                Hand: config.Wrist.ResolveHand(),
                WidthMeters: config.Wrist.WidthMeters,
                Curvature: config.Wrist.Curvature,
                ShowDotThreshold: config.Wrist.ShowDotThreshold,
                HideDotThreshold: config.Wrist.HideDotThreshold,
                Opacity: config.Wrist.ResolveOpacity()));
        }

        if (preference == OverlayHostPreference.AutoSteamVrOrStandby)
        {
            return new StandbyRuntimeHost();
        }

        string fallbackTitle = config.DemoMode
            ? "VR Wrist Controller, Desktop Demo"
            : "VR Wrist Controller, Desktop Preview";
        return new DesktopPreviewHost(fallbackTitle);
    }
}
