using VrT3Code.Audio.Osc;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.App.Configuration;

public sealed class WristOverlayConfig
{
    public string Hand { get; set; } = "left";

    public float WidthMeters { get; set; } = 0.28f;

    public float Curvature { get; set; } = 0.18f;

    public float ShowDotThreshold { get; set; } = 0.62f;

    public float HideDotThreshold { get; set; } = 0.44f;

    public float Opacity { get; set; } = 0.95f;

    public WristHand ResolveHand() =>
        Hand.Equals("right", StringComparison.OrdinalIgnoreCase) ? WristHand.Right : WristHand.Left;

    public float ResolveOpacity() => Math.Clamp(Opacity, 0.25f, 1.0f);
}

public sealed class VoiceOverlayConfig
{
    public string MicrophoneDeviceId { get; set; } = string.Empty;

    public string VoiceProvider { get; set; } = "environment";

    public string OpenRouterSpeechModel { get; set; } = "openai/whisper-large-v3-turbo";

    public int SampleRateHz { get; set; } = 16000;

    public bool PreferPcm16 { get; set; } = true;

    public string VrcOscMuteMode { get; set; } = "autoMuteWhileRecording";

    public string VrcOscHost { get; set; } = "127.0.0.1";

    public int VrcOscSendPort { get; set; } = 9000;

    public int VrcOscListenPort { get; set; } = 9001;

    public T3VoiceProviderKind ResolveVoiceProvider() => T3VoiceProviderParser.Parse(VoiceProvider);

    public VrcOscConfig ToOscConfig()
    {
        VrcOscMuteMode mode = VrcOscMuteMode.ToLowerInvariant() switch
        {
            "off" or "none" or "disabled" => Audio.Osc.VrcOscMuteMode.Off,
            "requirealreadymuted" or "require_muted" => Audio.Osc.VrcOscMuteMode.RequireAlreadyMuted,
            _ => Audio.Osc.VrcOscMuteMode.AutoMuteWhileRecording,
        };

        return new VrcOscConfig(mode, VrcOscHost, VrcOscSendPort, VrcOscListenPort);
    }
}

public sealed class AppConfig
{
    public string ServerUrl { get; set; } = "http://127.0.0.1:3773";

    public string AccessToken { get; set; } = string.Empty;

    public string PairingToken { get; set; } = string.Empty;

    public bool DemoMode { get; set; }

    public bool DesktopPreview { get; set; }

    public bool StartMinimized { get; set; }

    public string LimitsMode { get; set; } = "active";

    public WristOverlayConfig Wrist { get; set; } = new();

    public VoiceOverlayConfig Voice { get; set; } = new();

    public UsageLimitsMode ResolveLimitsMode() =>
        LimitsMode.Equals("pinned", StringComparison.OrdinalIgnoreCase)
            ? UsageLimitsMode.Pinned
            : UsageLimitsMode.Active;
}
