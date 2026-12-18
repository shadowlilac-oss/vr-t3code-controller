using System.Drawing;
using System.Windows.Forms;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.VrRuntime.Settings;

/// <summary>
/// Clean native dark settings and control window for configuring T3 Code connection,
/// microphone device, T3 Code speech provider, VRChat OSC mute mode, and wrist anchor.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly Func<SettingsSnapshot> _getSnapshot;
    private readonly Action<SettingsUpdateRequest> _onSaveAndApply;
    private readonly Action _onOpenPreview;
    private readonly Func<(bool Ok, string Message)> _onRegisterSteamVr;
    private readonly Func<IReadOnlyList<AudioInputDeviceInfo>> _onRefreshMics;

    private readonly Label _statusDot;
    private readonly Label _statusLabel;
    private readonly TextBox _serverUrlBox;
    private readonly TextBox _tokenBox;
    private readonly CheckBox _demoModeCheck;

    private readonly ComboBox _micCombo;
    private readonly ComboBox _sttProviderCombo;
    private readonly TextBox _openRouterModelBox;

    private readonly ComboBox _vrcMuteCombo;
    private readonly TextBox _oscHostBox;
    private readonly TextBox _oscSendPortBox;
    private readonly TextBox _oscListenPortBox;
    private readonly ComboBox _handCombo;
    private readonly TrackBar _opacitySlider;
    private readonly Label _opacityValueLabel;
    private readonly Label _feedbackLabel;

    private IReadOnlyList<AudioInputDeviceInfo> _mics = Array.Empty<AudioInputDeviceInfo>();
    private IReadOnlyList<T3VoiceProviderOption> _sttOptions = Array.Empty<T3VoiceProviderOption>();
    private bool _allowCloseExit;

    public SettingsForm(
        Func<SettingsSnapshot> getSnapshot,
        Action<SettingsUpdateRequest> onSaveAndApply,
        Action onOpenPreview,
        Func<(bool Ok, string Message)> onRegisterSteamVr,
        Func<IReadOnlyList<AudioInputDeviceInfo>> onRefreshMics)
    {
        _getSnapshot = getSnapshot;
        _onSaveAndApply = onSaveAndApply;
        _onOpenPreview = onOpenPreview;
        _onRegisterSteamVr = onRegisterSteamVr;
        _onRefreshMics = onRefreshMics;

        Text = "T3 Code VR Wrist Controller";
        BackColor = DarkThemeHelper.WindowBg;
        ForeColor = DarkThemeHelper.TextPrimary;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(560, 672);
        Font = new Font("Segoe UI", 9.5f);

        HandleCreated += (_, _) => DarkThemeHelper.EnableDarkTitleBar(this);

        // 1. Connection section
        Panel connCard = DarkThemeHelper.CreateSectionCard("T3 Code connection", 528, 162, 16, 14);
        _statusDot = new Label { Text = "●", Location = new Point(195, 11), AutoSize = true, ForeColor = DarkThemeHelper.AccentAmber, Font = new Font("Segoe UI", 10f) };
        _statusLabel = new Label { Text = "Connecting...", Location = new Point(214, 12), Size = new Size(298, 22), ForeColor = DarkThemeHelper.TextMuted, Font = new Font("Segoe UI", 9f) };
        connCard.Controls.Add(_statusDot);
        connCard.Controls.Add(_statusLabel);

        connCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Server URL", 14, 42));
        _serverUrlBox = DarkThemeHelper.CreateTextBox(14, 62, 340);
        connCard.Controls.Add(_serverUrlBox);

        _demoModeCheck = new CheckBox
        {
            Text = "Demo mode",
            Location = new Point(372, 63),
            AutoSize = true,
            ForeColor = DarkThemeHelper.TextPrimary,
            Font = new Font("Segoe UI", 9.5f),
        };
        connCard.Controls.Add(_demoModeCheck);

        connCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Access or pairing token (optional for local T3 Code)", 14, 98));
        _tokenBox = DarkThemeHelper.CreateTextBox(14, 118, 498, password: true);
        connCard.Controls.Add(_tokenBox);
        Controls.Add(connCard);

        // 2. Voice & Microphone section
        Panel voiceCard = DarkThemeHelper.CreateSectionCard("Microphone and T3 Code speech", 528, 174, 16, 188);

        voiceCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Microphone", 14, 40));
        _micCombo = DarkThemeHelper.CreateComboBox(14, 60, 402);
        Button refreshMicBtn = DarkThemeHelper.CreateButton("Refresh", 424, 59, 88, 27);
        refreshMicBtn.Click += (_, _) => RefreshMicrophones();
        voiceCard.Controls.Add(_micCombo);
        voiceCard.Controls.Add(refreshMicBtn);

        voiceCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("T3 Code speech provider", 14, 98));
        _sttProviderCombo = DarkThemeHelper.CreateComboBox(14, 118, 278);
        _sttProviderCombo.SelectedIndexChanged += (_, _) => UpdateOpenRouterVisibility();
        voiceCard.Controls.Add(_sttProviderCombo);

        voiceCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("OpenRouter model", 304, 98));
        _openRouterModelBox = DarkThemeHelper.CreateTextBox(304, 118, 208);
        voiceCard.Controls.Add(_openRouterModelBox);
        Controls.Add(voiceCard);

        // 3. VR & VRChat section
        Panel vrCard = DarkThemeHelper.CreateSectionCard("VR overlay and VRChat OSC", 528, 222, 16, 374);

        vrCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("VRChat microphone mute", 14, 40));
        _vrcMuteCombo = DarkThemeHelper.CreateComboBox(14, 60, 240);
        _vrcMuteCombo.Items.AddRange(new object[]
        {
            "Auto-mute while recording",
            "Require VRChat already muted",
            "Off",
        });
        vrCard.Controls.Add(_vrcMuteCombo);

        vrCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Wrist hand", 272, 40));
        _handCombo = DarkThemeHelper.CreateComboBox(272, 60, 120);
        _handCombo.Items.AddRange(new object[] { "Left wrist", "Right wrist" });
        vrCard.Controls.Add(_handCombo);

        Button autoLaunchBtn = DarkThemeHelper.CreateButton("SteamVR auto-launch", 400, 58, 112, 28);
        autoLaunchBtn.Font = new Font("Segoe UI", 8.5f);
        autoLaunchBtn.Click += (_, _) => HandleRegisterSteamVr();
        vrCard.Controls.Add(autoLaunchBtn);

        vrCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Overlay opacity", 14, 98));
        _opacityValueLabel = new Label
        {
            Text = "95%",
            Location = new Point(462, 98),
            Size = new Size(50, 20),
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = DarkThemeHelper.TextPrimary,
            Font = new Font("Segoe UI Semibold", 9.2f),
        };
        vrCard.Controls.Add(_opacityValueLabel);

        _opacitySlider = new TrackBar
        {
            Location = new Point(10, 116),
            Size = new Size(506, 36),
            Minimum = 25,
            Maximum = 100,
            TickFrequency = 5,
            SmallChange = 5,
            LargeChange = 10,
            Value = 95,
            BackColor = DarkThemeHelper.CardBg,
            TickStyle = TickStyle.None,
            AutoSize = false,
        };
        _opacitySlider.ValueChanged += (_, _) => _opacityValueLabel.Text = $"{_opacitySlider.Value}%";
        vrCard.Controls.Add(_opacitySlider);

        vrCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("OSC host", 14, 156));
        _oscHostBox = DarkThemeHelper.CreateTextBox(14, 176, 180);
        vrCard.Controls.Add(_oscHostBox);

        vrCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Send port", 206, 156));
        _oscSendPortBox = DarkThemeHelper.CreateTextBox(206, 176, 90);
        vrCard.Controls.Add(_oscSendPortBox);

        vrCard.Controls.Add(DarkThemeHelper.CreateFieldLabel("Listen port", 308, 156));
        _oscListenPortBox = DarkThemeHelper.CreateTextBox(308, 176, 90);
        vrCard.Controls.Add(_oscListenPortBox);
        Controls.Add(vrCard);

        // Footer controls
        _feedbackLabel = new Label
        {
            Text = string.Empty,
            Location = new Point(16, 604),
            Size = new Size(528, 20),
            ForeColor = DarkThemeHelper.AccentGreen,
            Font = new Font("Segoe UI", 8.8f),
        };
        Controls.Add(_feedbackLabel);

        Button previewBtn = DarkThemeHelper.CreateButton("Desktop preview", 16, 628, 152, 34);
        previewBtn.Click += (_, _) => _onOpenPreview();
        Controls.Add(previewBtn);

        Button trayBtn = DarkThemeHelper.CreateButton("Hide to tray", 276, 628, 124, 34);
        trayBtn.Click += (_, _) => Hide();
        Controls.Add(trayBtn);

        Button saveBtn = DarkThemeHelper.CreateButton("Save and apply", 408, 628, 136, 34, primary: true);
        saveBtn.Click += (_, _) => HandleSave();
        Controls.Add(saveBtn);

        LoadFromSnapshot(_getSnapshot());
    }

    public void AllowExit() => _allowCloseExit = true;

    public void UpdateLiveStatus(bool connected, string statusText, IReadOnlyList<T3VoiceProviderOption>? sttProviders)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        BeginInvoke(() =>
        {
            _statusDot.ForeColor = connected ? DarkThemeHelper.AccentGreen : DarkThemeHelper.AccentAmber;
            _statusLabel.Text = statusText;
            if (sttProviders is { Count: > 0 } && !_sttOptions.SequenceEqual(sttProviders))
            {
                PopulateVoiceProviders(sttProviders, GetSelectedVoiceProvider());
            }
        });
    }

    public void RefreshLiveSnapshot()
    {
        if (IsDisposed)
        {
            return;
        }

        SettingsSnapshot snap = _getSnapshot();
        _statusDot.ForeColor = snap.IsConnected ? DarkThemeHelper.AccentGreen : DarkThemeHelper.AccentAmber;
        _statusLabel.Text = snap.ConnectionStatusText;
        PopulateMicrophones(snap.AvailableMicrophones, GetSelectedMicId() ?? snap.SelectedMicDeviceId);
        if (snap.AvailableVoiceProviders.Count > 0 && !_sttOptions.SequenceEqual(snap.AvailableVoiceProviders))
        {
            PopulateVoiceProviders(snap.AvailableVoiceProviders, GetSelectedVoiceProvider());
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowCloseExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    private void LoadFromSnapshot(SettingsSnapshot snap)
    {
        _statusDot.ForeColor = snap.IsConnected ? DarkThemeHelper.AccentGreen : DarkThemeHelper.AccentAmber;
        _statusLabel.Text = snap.ConnectionStatusText;
        _serverUrlBox.Text = snap.ServerUrl;
        _tokenBox.Text = !string.IsNullOrEmpty(snap.AccessToken) ? snap.AccessToken : snap.PairingToken;
        _demoModeCheck.Checked = snap.DemoMode;

        PopulateMicrophones(snap.AvailableMicrophones, snap.SelectedMicDeviceId);
        PopulateVoiceProviders(snap.AvailableVoiceProviders, snap.SelectedVoiceProvider);
        _openRouterModelBox.Text = snap.OpenRouterModel;
        UpdateOpenRouterVisibility();

        _vrcMuteCombo.SelectedIndex = snap.VrcOscMuteMode.ToLowerInvariant() switch
        {
            "off" or "none" or "disabled" => 2,
            "requirealreadymuted" or "require_muted" => 1,
            _ => 0,
        };

        _handCombo.SelectedIndex = snap.WristHand == WristHand.Right ? 1 : 0;
        int opacityPct = Math.Clamp((int)MathF.Round(snap.Opacity * 100f), 25, 100);
        _opacitySlider.Value = opacityPct;
        _opacityValueLabel.Text = $"{opacityPct}%";
        _oscHostBox.Text = snap.VrcOscHost;
        _oscSendPortBox.Text = snap.VrcOscSendPort.ToString();
        _oscListenPortBox.Text = snap.VrcOscListenPort.ToString();
    }

    private void PopulateMicrophones(IReadOnlyList<AudioInputDeviceInfo> devices, string? selectedId)
    {
        _mics = devices;
        _micCombo.Items.Clear();
        int selectIdx = 0;

        for (int i = 0; i < devices.Count; i++)
        {
            AudioInputDeviceInfo dev = devices[i];
            string label = dev.IsDefault && !string.IsNullOrEmpty(dev.DeviceId)
                ? $"{dev.Name} (Default)"
                : dev.Name;
            _micCombo.Items.Add(label);

            if (!string.IsNullOrEmpty(selectedId) &&
                string.Equals(dev.DeviceId, selectedId, StringComparison.Ordinal))
            {
                selectIdx = i;
            }
        }

        if (_micCombo.Items.Count > 0)
        {
            _micCombo.SelectedIndex = selectIdx;
        }
    }

    private void PopulateVoiceProviders(IReadOnlyList<T3VoiceProviderOption> options, T3VoiceProviderKind selected)
    {
        _sttOptions = options.Count > 0
            ? options
            : new[]
            {
                new T3VoiceProviderOption(T3VoiceProviderKind.Environment, "environment", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Environment), true),
                new T3VoiceProviderOption(T3VoiceProviderKind.OpenAi, "openai", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.OpenAi), false),
                new T3VoiceProviderOption(T3VoiceProviderKind.Xai, "xai", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Xai), false),
                new T3VoiceProviderOption(T3VoiceProviderKind.OpenRouter, "openrouter", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.OpenRouter), false),
                new T3VoiceProviderOption(T3VoiceProviderKind.ElevenLabs, "elevenlabs", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.ElevenLabs), false),
            };

        _sttProviderCombo.Items.Clear();
        int selectIdx = 0;

        for (int i = 0; i < _sttOptions.Count; i++)
        {
            T3VoiceProviderOption opt = _sttOptions[i];
            string suffix = opt.Kind == T3VoiceProviderKind.Environment
                ? string.Empty
                : (opt.IsConfigured ? " [Ready]" : " [Configure in T3 Code]");
            _sttProviderCombo.Items.Add(opt.DisplayName + suffix);
            if (opt.Kind == selected)
            {
                selectIdx = i;
            }
        }

        if (_sttProviderCombo.Items.Count > 0)
        {
            _sttProviderCombo.SelectedIndex = selectIdx;
        }
    }

    private void RefreshMicrophones()
    {
        string? currentId = GetSelectedMicId();
        PopulateMicrophones(_onRefreshMics(), currentId);
        _feedbackLabel.ForeColor = DarkThemeHelper.TextMuted;
        int micCount = Math.Max(0, _mics.Count - 1);
        _feedbackLabel.Text = $"Found {micCount} active microphone(s).";
    }

    private void HandleRegisterSteamVr()
    {
        (bool ok, string msg) = _onRegisterSteamVr();
        _feedbackLabel.ForeColor = ok ? DarkThemeHelper.AccentGreen : DarkThemeHelper.AccentAmber;
        _feedbackLabel.Text = msg;
    }

    private void HandleSave()
    {
        int sendPort = int.TryParse(_oscSendPortBox.Text.Trim(), out int sp) && sp > 0 && sp <= 65535 ? sp : 9000;
        int listenPort = int.TryParse(_oscListenPortBox.Text.Trim(), out int lp) && lp >= 0 && lp <= 65535 ? lp : 9001;
        string vrcMode = _vrcMuteCombo.SelectedIndex switch
        {
            1 => "requireAlreadyMuted",
            2 => "off",
            _ => "autoMuteWhileRecording",
        };

        string rawToken = _tokenBox.Text.Trim();
        bool looksLikePairing = rawToken.StartsWith("t3p_", StringComparison.OrdinalIgnoreCase);

        var update = new SettingsUpdateRequest(
            ServerUrl: string.IsNullOrWhiteSpace(_serverUrlBox.Text) ? "http://127.0.0.1:3773" : _serverUrlBox.Text.Trim(),
            AccessToken: looksLikePairing ? string.Empty : rawToken,
            PairingToken: looksLikePairing ? rawToken : string.Empty,
            DemoMode: _demoModeCheck.Checked,
            SelectedMicDeviceId: GetSelectedMicId(),
            SelectedVoiceProvider: GetSelectedVoiceProvider(),
            OpenRouterModel: _openRouterModelBox.Text.Trim(),
            VrcOscMuteMode: vrcMode,
            VrcOscHost: string.IsNullOrWhiteSpace(_oscHostBox.Text) ? "127.0.0.1" : _oscHostBox.Text.Trim(),
            VrcOscSendPort: sendPort,
            VrcOscListenPort: listenPort,
            WristHand: _handCombo.SelectedIndex == 1 ? WristHand.Right : WristHand.Left,
            Opacity: _opacitySlider.Value / 100f);

        _onSaveAndApply(update);
        _feedbackLabel.ForeColor = DarkThemeHelper.AccentGreen;
        _feedbackLabel.Text = "Saved settings and applied changes.";
    }

    private string? GetSelectedMicId()
    {
        int idx = _micCombo.SelectedIndex;
        if (idx < 0 || idx >= _mics.Count)
        {
            return null;
        }

        string id = _mics[idx].DeviceId;
        return string.IsNullOrEmpty(id) ? null : id;
    }

    private T3VoiceProviderKind GetSelectedVoiceProvider()
    {
        int idx = _sttProviderCombo.SelectedIndex;
        return idx >= 0 && idx < _sttOptions.Count
            ? _sttOptions[idx].Kind
            : T3VoiceProviderKind.Environment;
    }

    private void UpdateOpenRouterVisibility()
    {
        _openRouterModelBox.Enabled = GetSelectedVoiceProvider() == T3VoiceProviderKind.OpenRouter;
    }
}
