using System.Drawing;
using System.Windows.Forms;
using VrT3Code.Domain.Models;

namespace VrT3Code.VrRuntime.Settings;

/// <summary>
/// Runs the desktop companion UI on a dedicated WinForms STA thread:
/// system tray icon, dark SettingsForm, and clean application exit coordination.
/// </summary>
public sealed class TrayApplicationHost : IDisposable
{
    private readonly Func<SettingsSnapshot> _getSnapshot;
    private readonly Action<SettingsUpdateRequest> _onSaveAndApply;
    private readonly Action _onToggleDesktopPreview;
    private readonly Func<(bool Ok, string Message)> _onRegisterSteamVr;
    private readonly Func<IReadOnlyList<AudioInputDeviceInfo>> _onRefreshMics;
    private readonly Action _onExitRequested;
    private readonly bool _startMinimized;

    private SettingsForm? _settingsForm;
    private NotifyIcon? _trayIcon;
    private Thread? _uiThread;

    public TrayApplicationHost(
        Func<SettingsSnapshot> getSnapshot,
        Action<SettingsUpdateRequest> onSaveAndApply,
        Action onToggleDesktopPreview,
        Func<(bool Ok, string Message)> onRegisterSteamVr,
        Func<IReadOnlyList<AudioInputDeviceInfo>> onRefreshMics,
        Action onExitRequested,
        bool startMinimized)
    {
        _getSnapshot = getSnapshot;
        _onSaveAndApply = onSaveAndApply;
        _onToggleDesktopPreview = onToggleDesktopPreview;
        _onRegisterSteamVr = onRegisterSteamVr;
        _onRefreshMics = onRefreshMics;
        _onExitRequested = onExitRequested;
        _startMinimized = startMinimized;
    }

    public void Start()
    {
        _uiThread = new Thread(RunMessageLoop);
        _uiThread.SetApartmentState(ApartmentState.STA);
        _uiThread.IsBackground = true;
        _uiThread.Name = "VrT3Code.SettingsTray";
        _uiThread.Start();
    }

    public void NotifyStatus(bool connected, string statusText, IReadOnlyList<T3VoiceProviderOption>? sttProviders)
    {
        _settingsForm?.UpdateLiveStatus(connected, statusText, sttProviders);
    }

    public void Dispose()
    {
        SettingsForm? form = _settingsForm;
        if (form is not null && !form.IsDisposed && form.IsHandleCreated)
        {
            try
            {
                form.BeginInvoke(() =>
                {
                    form.AllowExit();
                    if (_trayIcon is not null)
                    {
                        _trayIcon.Visible = false;
                        _trayIcon.Dispose();
                    }

                    form.Close();
                    Application.ExitThread();
                });
            }
            catch
            {
                // UI thread already shutting down.
            }
        }
    }

    private void RunMessageLoop()
    {
        DarkThemeHelper.EnsureWinFormsInitialized();

        _settingsForm = new SettingsForm(
            _getSnapshot,
            _onSaveAndApply,
            _onToggleDesktopPreview,
            _onRegisterSteamVr,
            _onRefreshMics);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Settings", null, (_, _) => ShowSettings());
        menu.Items.Add("Open Desktop Preview", null, (_, _) => _onToggleDesktopPreview());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _settingsForm.AllowExit();
            _onExitRequested();
            Application.ExitThread();
        });

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "T3 Code VR Wrist Controller",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _trayIcon.DoubleClick += (_, _) => ShowSettings();

        if (!_startMinimized)
        {
            _settingsForm.Show();
        }

        Application.Run();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _settingsForm.Dispose();
    }

    private void ShowSettings()
    {
        if (_settingsForm is null || _settingsForm.IsDisposed)
        {
            return;
        }

        _settingsForm.RefreshLiveSnapshot();
        _settingsForm.Show();
        _settingsForm.WindowState = FormWindowState.Normal;
        _settingsForm.Activate();
    }
}
