using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;
using VrT3Code.VrRuntime.Installer;

namespace VrT3Code.VrRuntime.Settings;

/// <summary>
/// Modern DPI-independent dark WPF settings window for configuring T3 Code connection,
/// microphone, VRChat OSC mute, wrist hand, SteamVR auto-launch, and overlay opacity.
/// </summary>
public partial class SettingsWindow : Window
{
    private static readonly SolidColorBrush ConnectedBrush = new(System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99));
    private static readonly SolidColorBrush PendingBrush = new(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush MutedBrush = new(System.Windows.Media.Color.FromRgb(0x93, 0x97, 0xAC));

    private readonly Func<SettingsSnapshot> _getSnapshot;
    private readonly Action<SettingsUpdateRequest> _onSaveAndApply;
    private readonly Action _onOpenPreview;
    private readonly Func<(bool Ok, string Message)> _onRegisterSteamVr;
    private readonly Func<IReadOnlyList<AudioInputDeviceInfo>> _onRefreshMics;
    private readonly Action? _onExitForUpdate;

    private IReadOnlyList<AudioInputDeviceInfo> _mics = Array.Empty<AudioInputDeviceInfo>();
    private UpdateCheckResult? _pendingUpdate;
    private bool _isUpdating;
    private bool _allowCloseExit;

    public SettingsWindow(
        Func<SettingsSnapshot> getSnapshot,
        Action<SettingsUpdateRequest> onSaveAndApply,
        Action onOpenPreview,
        Func<(bool Ok, string Message)> onRegisterSteamVr,
        Func<IReadOnlyList<AudioInputDeviceInfo>> onRefreshMics,
        Action? onExitForUpdate = null)
    {
        _getSnapshot = getSnapshot;
        _onSaveAndApply = onSaveAndApply;
        _onOpenPreview = onOpenPreview;
        _onRegisterSteamVr = onRegisterSteamVr;
        _onRefreshMics = onRefreshMics;
        _onExitForUpdate = onExitForUpdate;

        InitializeComponent();
        SourceInitialized += (_, _) => DarkThemeHelper.EnableDarkTitleBar(this);
        LoadFromSnapshot(_getSnapshot());
    }

    public void AllowExit() => _allowCloseExit = true;

    public void UpdateLiveStatus(bool connected, string statusText)
    {
        if (Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(() =>
        {
            StatusDot.Fill = connected ? ConnectedBrush : PendingBrush;
            StatusText.Text = statusText;
        });
    }

    public void RefreshLiveSnapshot()
    {
        SettingsSnapshot snap = _getSnapshot();
        StatusDot.Fill = snap.IsConnected ? ConnectedBrush : PendingBrush;
        StatusText.Text = snap.ConnectionStatusText;
        PopulateMicrophones(snap.AvailableMicrophones, GetSelectedMicId() ?? snap.SelectedMicDeviceId);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowCloseExit)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void LoadFromSnapshot(SettingsSnapshot snap)
    {
        StatusDot.Fill = snap.IsConnected ? ConnectedBrush : PendingBrush;
        StatusText.Text = snap.ConnectionStatusText;

        ServerUrlBox.Text = snap.ServerUrl;
        TokenBox.Password = !string.IsNullOrEmpty(snap.AccessToken) ? snap.AccessToken : snap.PairingToken;
        UpdateTokenPlaceholder();

        PopulateMicrophones(snap.AvailableMicrophones, snap.SelectedMicDeviceId);

        VrcMuteCombo.SelectedIndex = snap.VrcOscMuteMode.ToLowerInvariant() switch
        {
            "off" or "none" or "disabled" => 2,
            "requirealreadymuted" or "require_muted" => 1,
            _ => 0,
        };

        OscHostBox.Text = snap.VrcOscHost;
        OscSendPortBox.Text = snap.VrcOscSendPort.ToString();
        OscListenPortBox.Text = snap.VrcOscListenPort.ToString();

        LeftHandRadio.IsChecked = snap.WristHand != WristHand.Right;
        RightHandRadio.IsChecked = snap.WristHand == WristHand.Right;

        int opacityPct = Math.Clamp((int)MathF.Round(snap.Opacity * 100f), 25, 100);
        OpacitySlider.Value = opacityPct;
        OpacityValueText.Text = $"{opacityPct}%";
    }

    private void PopulateMicrophones(IReadOnlyList<AudioInputDeviceInfo> devices, string? selectedId)
    {
        _mics = devices;
        MicCombo.Items.Clear();
        int selectIdx = 0;

        for (int i = 0; i < devices.Count; i++)
        {
            AudioInputDeviceInfo dev = devices[i];
            string label = dev.IsDefault && !string.IsNullOrEmpty(dev.DeviceId)
                ? $"{dev.Name} (Default)"
                : dev.Name;
            MicCombo.Items.Add(label);

            if (!string.IsNullOrEmpty(selectedId) &&
                string.Equals(dev.DeviceId, selectedId, StringComparison.Ordinal))
            {
                selectIdx = i;
            }
        }

        if (MicCombo.Items.Count > 0)
        {
            MicCombo.SelectedIndex = selectIdx;
        }
    }

    private void OnTokenPasswordChanged(object sender, RoutedEventArgs e) => UpdateTokenPlaceholder();

    private void UpdateTokenPlaceholder()
    {
        TokenPlaceholder.Visibility = string.IsNullOrEmpty(TokenBox.Password)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValueText is not null)
        {
            OpacityValueText.Text = $"{(int)Math.Round(e.NewValue)}%";
        }
    }

    private void OnRefreshMicsClick(object sender, RoutedEventArgs e)
    {
        string? currentId = GetSelectedMicId();
        PopulateMicrophones(_onRefreshMics(), currentId);
        int micCount = Math.Max(0, _mics.Count - 1);
        ShowFeedback($"Found {micCount} active microphone(s).", MutedBrush);
    }

    private void OnRegisterSteamVrClick(object sender, RoutedEventArgs e)
    {
        (bool ok, string msg) = _onRegisterSteamVr();
        ShowFeedback(msg, ok ? ConnectedBrush : PendingBrush);
    }

    private void OnOpenPreviewClick(object sender, RoutedEventArgs e) => _onOpenPreview();

    private async void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_isUpdating)
        {
            return;
        }

        _isUpdating = true;
        UpdateBtn.IsEnabled = false;
        try
        {
            if (_pendingUpdate is { UpdateAvailable: true } ready)
            {
                if (!string.IsNullOrWhiteSpace(ready.SetupDownloadUrl))
                {
                    UpdateBtn.Content = "Downloading...";
                    ShowFeedback($"Downloading v{ready.LatestVersion}...", MutedBrush);
                    var progress = new Progress<int>(pct =>
                    {
                        UpdateBtn.Content = $"Downloading {pct}%";
                        ShowFeedback($"Downloading v{ready.LatestVersion} ({pct}%)...", MutedBrush);
                    });

                    string setupPath = await UpdateService.DownloadSetupAsync(
                        ready.SetupDownloadUrl,
                        ready.LatestVersion,
                        progress);

                    ShowFeedback($"Applying v{ready.LatestVersion} and restarting...", ConnectedBrush);
                    UpdateService.LaunchSilentUpdate(setupPath);
                    _onExitForUpdate?.Invoke();
                    return;
                }

                if (!string.IsNullOrWhiteSpace(ready.ReleasePageUrl))
                {
                    Process.Start(new ProcessStartInfo(ready.ReleasePageUrl) { UseShellExecute = true });
                    return;
                }
            }

            UpdateBtn.Content = "Checking...";
            ShowFeedback("Checking GitHub Releases...", MutedBrush);
            UpdateCheckResult result = await UpdateService.CheckForUpdateAsync();
            _pendingUpdate = result;

            if (result.UpdateAvailable)
            {
                UpdateBtn.Content = $"Update to v{result.LatestVersion}";
                ShowFeedback(result.Message, ConnectedBrush);
            }
            else
            {
                UpdateBtn.Content = "Check for updates";
                ShowFeedback(result.Message, MutedBrush);
            }
        }
        catch (Exception ex)
        {
            UpdateBtn.Content = _pendingUpdate is { UpdateAvailable: true } u
                ? $"Update to v{u.LatestVersion}"
                : "Check for updates";
            ShowFeedback($"Update check failed: {ex.Message}", PendingBrush);
        }
        finally
        {
            _isUpdating = false;
            UpdateBtn.IsEnabled = true;
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnHideToTrayClick(object sender, RoutedEventArgs e) => Hide();

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        int sendPort = int.TryParse(OscSendPortBox.Text.Trim(), out int sp) && sp > 0 && sp <= 65535 ? sp : 9000;
        int listenPort = int.TryParse(OscListenPortBox.Text.Trim(), out int lp) && lp >= 0 && lp <= 65535 ? lp : 9001;
        string vrcMode = VrcMuteCombo.SelectedIndex switch
        {
            1 => "requireAlreadyMuted",
            2 => "off",
            _ => "autoMuteWhileRecording",
        };

        string rawToken = TokenBox.Password.Trim();

        var update = new SettingsUpdateRequest(
            ServerUrl: string.IsNullOrWhiteSpace(ServerUrlBox.Text) ? "http://127.0.0.1:3773" : ServerUrlBox.Text.Trim(),
            AccessToken: string.Empty,
            PairingToken: rawToken,
            SelectedMicDeviceId: GetSelectedMicId(),
            VrcOscMuteMode: vrcMode,
            VrcOscHost: string.IsNullOrWhiteSpace(OscHostBox.Text) ? "127.0.0.1" : OscHostBox.Text.Trim(),
            VrcOscSendPort: sendPort,
            VrcOscListenPort: listenPort,
            WristHand: RightHandRadio.IsChecked == true ? WristHand.Right : WristHand.Left,
            Opacity: (float)Math.Round(OpacitySlider.Value) / 100f);

        _onSaveAndApply(update);
        ServerUrlBox.Text = _getSnapshot().ServerUrl;
        ShowFeedback("Settings saved and applied.", ConnectedBrush);
    }

    private void ShowFeedback(string text, System.Windows.Media.Brush brush)
    {
        FeedbackText.Text = text;
        FeedbackText.Foreground = brush;
        FeedbackText.Visibility = Visibility.Visible;
    }

    private string? GetSelectedMicId()
    {
        int idx = MicCombo.SelectedIndex;
        if (idx < 0 || idx >= _mics.Count)
        {
            return null;
        }

        string id = _mics[idx].DeviceId;
        return string.IsNullOrEmpty(id) ? null : id;
    }
}
