using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.VrRuntime.Settings;

public sealed record SettingsSnapshot(
    string ServerUrl,
    string AccessToken,
    string PairingToken,
    bool IsConnected,
    string ConnectionStatusText,
    string? SelectedMicDeviceId,
    IReadOnlyList<AudioInputDeviceInfo> AvailableMicrophones,
    string VrcOscMuteMode,
    string VrcOscHost,
    int VrcOscSendPort,
    int VrcOscListenPort,
    WristHand WristHand,
    float Opacity,
    bool IsSteamVrActive);

public sealed record SettingsUpdateRequest(
    string ServerUrl,
    string AccessToken,
    string PairingToken,
    string? SelectedMicDeviceId,
    string VrcOscMuteMode,
    string VrcOscHost,
    int VrcOscSendPort,
    int VrcOscListenPort,
    WristHand WristHand,
    float Opacity);
