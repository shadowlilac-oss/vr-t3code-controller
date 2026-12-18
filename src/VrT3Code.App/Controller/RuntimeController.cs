using VrT3Code.App.Configuration;
using VrT3Code.Audio.Capture;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.VrRuntime.OpenVr;
using VrT3Code.VrRuntime.Settings;

namespace VrT3Code.App.Controller;

/// <summary>
/// Supervises the desktop Settings UI / system tray alongside the live overlay runtime loop.
/// Seamlessly hot-reloads settings, attaches SteamVR when launched, and toggles Desktop Preview on demand.
/// </summary>
public sealed class RuntimeController : IDisposable
{
    private readonly string? _explicitConfigPath;
    private readonly bool _enableTrayUi;
    private readonly object _sync = new();
    private readonly CancellationTokenSource _rootCts = new();

    private AppConfig _config;
    private bool _desktopPreviewRequested;
    private CancellationTokenSource? _sessionCts;
    private OverlayApplicationLoop? _activeLoop;
    private TrayApplicationHost? _trayHost;

    public RuntimeController(AppConfig initialConfig, string? explicitConfigPath, bool enableTrayUi)
    {
        _config = initialConfig;
        _explicitConfigPath = explicitConfigPath;
        _enableTrayUi = enableTrayUi;
        _desktopPreviewRequested = initialConfig.DesktopPreview;
    }

    public async Task RunAsync(CancellationToken externalToken)
    {
        using CancellationTokenRegistration extReg = externalToken.Register(() => _rootCts.Cancel());

        if (_enableTrayUi)
        {
            _trayHost = new TrayApplicationHost(
                getSnapshot: BuildSettingsSnapshot,
                onSaveAndApply: HandleSettingsSave,
                onToggleDesktopPreview: HandleRequestDesktopPreview,
                onRegisterSteamVr: HandleRegisterSteamVr,
                onRefreshMics: ListMicrophonesSafe,
                onExitRequested: () => _rootCts.Cancel(),
                startMinimized: _config.StartMinimized);
            _trayHost.Start();
        }

        try
        {
            await SuperviseOverlayLoopAsync(_rootCts.Token);
        }
        finally
        {
            _trayHost?.Dispose();
        }
    }

    public void Dispose()
    {
        _rootCts.Cancel();
        lock (_sync)
        {
            _sessionCts?.Cancel();
            _sessionCts?.Dispose();
            _sessionCts = null;
        }

        _trayHost?.Dispose();
        _rootCts.Dispose();
    }

    private async Task SuperviseOverlayLoopAsync(CancellationToken rootToken)
    {
        while (!rootToken.IsCancellationRequested)
        {
            AppConfig snapshotConfig;
            OverlayHostPreference hostPref;
            CancellationTokenSource sessionCts;

            lock (_sync)
            {
                snapshotConfig = _config;
                if (_desktopPreviewRequested)
                {
                    hostPref = OverlayHostPreference.DesktopPreview;
                }
                else
                {
                    hostPref = _enableTrayUi
                        ? OverlayHostPreference.AutoSteamVrOrStandby
                        : OverlayHostPreference.AutoSteamVrOrDesktop;
                }

                _sessionCts?.Dispose();
                sessionCts = CancellationTokenSource.CreateLinkedTokenSource(rootToken);
                _sessionCts = sessionCts;
            }

            await using OverlayApplicationLoop loop = ServiceComposition.CreateApplication(snapshotConfig, hostPref);
            loop.SnapshotObserved += OnSnapshotObserved;

            lock (_sync)
            {
                _activeLoop = loop;
            }

            try
            {
                await loop.RunAsync(sessionCts.Token);

                // If the user closed the Desktop Preview window, return to SteamVR/standby when tray is active.
                if (hostPref == OverlayHostPreference.DesktopPreview)
                {
                    if (!_enableTrayUi)
                    {
                        break;
                    }

                    lock (_sync)
                    {
                        _desktopPreviewRequested = false;
                    }
                }
            }
            catch (OperationCanceledException) when (!rootToken.IsCancellationRequested)
            {
                // Expected when hot-reloading settings or toggling Desktop Preview.
            }
            catch (Exception ex) when (!rootToken.IsCancellationRequested)
            {
                _trayHost?.NotifyStatus(false, $"Runtime error: {ex.Message}", null);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), rootToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            finally
            {
                loop.SnapshotObserved -= OnSnapshotObserved;
                lock (_sync)
                {
                    if (ReferenceEquals(_activeLoop, loop))
                    {
                        _activeLoop = null;
                    }
                }
            }
        }
    }

    private void OnSnapshotObserved(BackendSnapshot snapshot)
    {
        string modeSuffix;
        lock (_sync)
        {
            modeSuffix = _activeLoop?.HostModeName ?? "Standby";
        }

        string statusText = $"{snapshot.ConnectionLabel} ({modeSuffix})";
        _trayHost?.NotifyStatus(snapshot.IsConnected, statusText, snapshot.VoiceStatus.AvailableProviders);
    }

    private SettingsSnapshot BuildSettingsSnapshot()
    {
        AppConfig cfg;
        BackendSnapshot? snap;
        string hostMode;
        lock (_sync)
        {
            cfg = _config;
            snap = _activeLoop?.CurrentSnapshot;
            hostMode = _activeLoop?.HostModeName ?? "Starting...";
        }

        bool isConnected = snap?.IsConnected ?? false;
        string statusText = snap is not null
            ? $"{snap.ConnectionLabel} ({hostMode})"
            : "Connecting to T3 Code...";

        IReadOnlyList<T3VoiceProviderOption> sttProviders = snap?.VoiceStatus.AvailableProviders
            ?? Array.Empty<T3VoiceProviderOption>();

        return new SettingsSnapshot(
            ServerUrl: cfg.ServerUrl,
            AccessToken: cfg.AccessToken,
            PairingToken: cfg.PairingToken,
            DemoMode: cfg.DemoMode,
            IsConnected: isConnected,
            ConnectionStatusText: statusText,
            SelectedMicDeviceId: string.IsNullOrWhiteSpace(cfg.Voice.MicrophoneDeviceId) ? null : cfg.Voice.MicrophoneDeviceId,
            AvailableMicrophones: ListMicrophonesSafe(),
            SelectedVoiceProvider: cfg.Voice.ResolveVoiceProvider(),
            OpenRouterModel: cfg.Voice.OpenRouterSpeechModel,
            AvailableVoiceProviders: sttProviders,
            VrcOscMuteMode: cfg.Voice.VrcOscMuteMode,
            VrcOscHost: cfg.Voice.VrcOscHost,
            VrcOscSendPort: cfg.Voice.VrcOscSendPort,
            VrcOscListenPort: cfg.Voice.VrcOscListenPort,
            WristHand: cfg.Wrist.ResolveHand(),
            WidthMeters: cfg.Wrist.WidthMeters,
            Curvature: cfg.Wrist.Curvature,
            Opacity: cfg.Wrist.ResolveOpacity(),
            IsSteamVrActive: string.Equals(hostMode, "SteamVR OpenVR Overlay", StringComparison.Ordinal));
    }

    private void HandleSettingsSave(SettingsUpdateRequest update)
    {
        lock (_sync)
        {
            _config.ServerUrl = ServiceComposition.ParseServerUri(update.ServerUrl).ToString().TrimEnd('/');
            _config.AccessToken = update.AccessToken;
            _config.PairingToken = update.PairingToken;
            _config.DemoMode = update.DemoMode;
            _config.Voice.MicrophoneDeviceId = update.SelectedMicDeviceId ?? string.Empty;
            _config.Voice.VoiceProvider = T3VoiceProviderParser.ToId(update.SelectedVoiceProvider);
            _config.Voice.OpenRouterSpeechModel = string.IsNullOrWhiteSpace(update.OpenRouterModel)
                ? "openai/whisper-large-v3-turbo"
                : update.OpenRouterModel.Trim();
            _config.Voice.VrcOscMuteMode = update.VrcOscMuteMode;
            _config.Voice.VrcOscHost = update.VrcOscHost;
            _config.Voice.VrcOscSendPort = update.VrcOscSendPort;
            _config.Voice.VrcOscListenPort = update.VrcOscListenPort;
            _config.Wrist.Hand = update.WristHand == Domain.Spatial.WristHand.Right ? "right" : "left";
            _config.Wrist.Opacity = Math.Clamp(update.Opacity, 0.25f, 1.0f);

            AppConfigLoader.Save(_config, _explicitConfigPath);
            _sessionCts?.Cancel();
        }
    }

    private void HandleRequestDesktopPreview()
    {
        lock (_sync)
        {
            _desktopPreviewRequested = true;
            _sessionCts?.Cancel();
        }
    }

    private static (bool Ok, string Message) HandleRegisterSteamVr()
    {
        string manifestPath = ServiceComposition.ResolveManifestPath();
        return VrManifestRegistrar.RegisterManifest(manifestPath, enableAutoLaunch: true);
    }

    private IReadOnlyList<AudioInputDeviceInfo> ListMicrophonesSafe()
    {
        OverlayApplicationLoop? loop;
        lock (_sync)
        {
            loop = _activeLoop;
        }

        if (loop is not null)
        {
            return loop.ListMicrophones();
        }

        using var probe = new WasapiMicCapture();
        return probe.ListInputDevices();
    }
}
