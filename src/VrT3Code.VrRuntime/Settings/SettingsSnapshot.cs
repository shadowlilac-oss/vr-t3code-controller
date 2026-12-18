using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.VrRuntime.Settings;

public sealed record SettingsSnapshot(
    string ServerUrl,
    string AccessToken,
    string PairingToken,
    bool DemoMode,
    bool IsConnected,
    string ConnectionStatusText,
    string? SelectedMicDeviceId,
    IReadOnlyList<AudioInputDeviceInfo> AvailableMicrophones,
    T3VoiceProviderKind SelectedVoiceProvider,
    string OpenRouterModel,
    IReadOnlyList<T3VoiceProviderOption> AvailableVoiceProviders,
    string VrcOscMuteMode,
    string VrcOscHost,
    int VrcOscSendPort,
    int VrcOscListenPort,
    WristHand WristHand,
    float WidthMeters,
    float Curvature,
    float Opacity,
    bool IsSteamVrActive);

public sealed record SettingsUpdateRequest(
    string ServerUrl,
    string AccessToken,
    string PairingToken,
    bool DemoMode,
    string? SelectedMicDeviceId,
    T3VoiceProviderKind SelectedVoiceProvider,
    string OpenRouterModel,
    string VrcOscMuteMode,
    string VrcOscHost,
    int VrcOscSendPort,
    int VrcOscListenPort,
    WristHand WristHand,
    float Opacity);
