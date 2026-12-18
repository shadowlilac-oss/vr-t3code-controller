using System.Windows;
using VrT3Code.VrRuntime.Settings;

namespace VrT3Code.VrRuntime.Installer;

/// <summary>
/// Sleek 2026 dark WPF 1-click installer and uninstaller window.
/// </summary>
public partial class InstallerWindow : Window
{
    private readonly bool _uninstallMode;
    private readonly bool _autoUpdateMode;
    private bool _isBusy;

    public InstallerWindow(bool uninstallMode = false, bool autoUpdateMode = false)
    {
        _uninstallMode = uninstallMode;
        _autoUpdateMode = autoUpdateMode;
        InitializeComponent();
        SourceInitialized += (_, _) => DarkThemeHelper.EnableDarkTitleBar(this);

        VersionBadge.Text = $"v{InstallEngine.AppVersion}";
        if (_uninstallMode)
        {
            Title = "Uninstall VR Wrist Controller";
            HeaderTitle.Text = "Uninstall VR Wrist Controller";
            HeaderSubtitle.Text = "Remove application and shortcuts";
            OptionsCard.Visibility = Visibility.Collapsed;
            UninstallCard.Visibility = Visibility.Visible;
            PathHint.Text = InstallEngine.InstallDirectory;
            ActionBtn.Content = "Uninstall";
            ActionBtn.Style = (Style)FindResource("DangerButton");
        }
        else if (_autoUpdateMode)
        {
            Title = "Updating VR Wrist Controller";
            HeaderTitle.Text = "Updating VR Wrist Controller";
            HeaderSubtitle.Text = "Installing new version and restarting";
            OptionsCard.Visibility = Visibility.Collapsed;
            PathHint.Text = "Your saved settings and pairing token are kept.";
            ActionBtn.Visibility = Visibility.Collapsed;
            CancelBtn.Visibility = Visibility.Collapsed;
            Loaded += (_, _) => _ = RunOperationAsync();
        }
    }

    public static void ShowModal(bool uninstallMode, bool autoUpdateMode = false)
    {
        var thread = new Thread(() =>
        {
            DarkThemeHelper.EnsureWinFormsInitialized();
            if (System.Windows.Application.Current is null)
            {
                _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            }

            var win = new InstallerWindow(uninstallMode, autoUpdateMode);
            _ = win.ShowDialog();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (!_isBusy)
        {
            Close();
        }
    }

    private async void OnActionClick(object sender, RoutedEventArgs e) => await RunOperationAsync();

    private async Task RunOperationAsync()
    {
        if (_isBusy)
        {
            return;
        }

        _isBusy = true;
        ActionBtn.IsEnabled = false;
        CancelBtn.IsEnabled = false;
        OptionsCard.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;

        var progress = new Progress<(int Percent, string Status)>(update =>
        {
            ProgressLabel.Text = update.Status;
            ProgressPercent.Text = $"{update.Percent}%";
            double trackWidth = Math.Max(1.0, ActualWidth - 44.0);
            ProgressFill.Width = trackWidth * (Math.Clamp(update.Percent, 0, 100) / 100.0);
        });

        try
        {
            if (_uninstallMode)
            {
                await InstallEngine.UninstallAsync(progress);
                await Task.Delay(450);
                Close();
                return;
            }

            if (_autoUpdateMode)
            {
                await Task.Delay(250);
                await InstallEngine.ApplyAutoUpdateAsync(progress);
                await Task.Delay(300);
                InstallEngine.LaunchInstalledApp();
                Close();
                return;
            }

            bool desktopShortcut = DesktopShortcutToggle.IsChecked == true;
            bool registerSteamVr = SteamVrToggle.IsChecked == true;
            await InstallEngine.InstallAsync(desktopShortcut, registerSteamVr, progress);
            await Task.Delay(350);
            InstallEngine.LaunchInstalledApp();
            Close();
        }
        catch (Exception ex)
        {
            _isBusy = false;
            ActionBtn.Visibility = Visibility.Visible;
            CancelBtn.Visibility = Visibility.Visible;
            ActionBtn.IsEnabled = true;
            CancelBtn.IsEnabled = true;
            OptionsCard.IsEnabled = true;
            ProgressLabel.Text = $"Failed: {ex.Message}";
        }
    }
}
