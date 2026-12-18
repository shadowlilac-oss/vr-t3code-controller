using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using VrT3Code.Domain.Models;
using WinForms = System.Windows.Forms;

namespace VrT3Code.VrRuntime.Settings;

/// <summary>
/// Runs the modern dark WPF SettingsWindow and Windows system tray NotifyIcon
/// on a dedicated STA thread with a WPF Dispatcher message loop.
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

    private SettingsWindow? _settingsWindow;
    private WinForms.NotifyIcon? _trayIcon;
    private Dispatcher? _dispatcher;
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

    public void NotifyStatus(bool connected, string statusText)
    {
        _settingsWindow?.UpdateLiveStatus(connected, statusText);
    }

    public void Dispose()
    {
        Dispatcher? dispatcher = _dispatcher;
        if (dispatcher is not null && !dispatcher.HasShutdownStarted)
        {
            try
            {
                _ = dispatcher.BeginInvoke(() =>
                {
                    if (_trayIcon is not null)
                    {
                        _trayIcon.Visible = false;
                        _trayIcon.Dispose();
                        _trayIcon = null;
                    }

                    if (_settingsWindow is not null)
                    {
                        _settingsWindow.AllowExit();
                        _settingsWindow.Close();
                    }

                    Dispatcher.ExitAllFrames();
                });
            }
            catch
            {
                // Dispatcher already shutting down.
            }
        }
    }

    private void RunMessageLoop()
    {
        DarkThemeHelper.EnsureWinFormsInitialized();
        _dispatcher = Dispatcher.CurrentDispatcher;

        // Ensure pack://application:,,, URI scheme is initialized for ResourceDictionary loading
        if (System.Windows.Application.Current is null)
        {
            _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        }

        _settingsWindow = new SettingsWindow(
            _getSnapshot,
            _onSaveAndApply,
            _onToggleDesktopPreview,
            _onRegisterSteamVr,
            _onRefreshMics,
            onExitForUpdate: () =>
            {
                _settingsWindow?.AllowExit();
                _onExitRequested();
                Dispatcher.ExitAllFrames();
            });

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Open Settings", null, (_, _) => ShowSettings());
        menu.Items.Add("Desktop Preview", null, (_, _) => _onToggleDesktopPreview());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _settingsWindow.AllowExit();
            _onExitRequested();
            Dispatcher.ExitAllFrames();
        });

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = DarkThemeHelper.LoadTrayIcon(),
            Text = "VR Wrist Controller",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _trayIcon.DoubleClick += (_, _) => ShowSettings();

        if (!_startMinimized)
        {
            _settingsWindow.Show();
        }

        Dispatcher.Run();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        _settingsWindow.AllowExit();
        _settingsWindow.Close();
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            return;
        }

        _settingsWindow.RefreshLiveSnapshot();
        _settingsWindow.Show();
        _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }
}
