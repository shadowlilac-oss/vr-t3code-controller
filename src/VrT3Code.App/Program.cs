using VrT3Code.App.Configuration;
using VrT3Code.App.Controller;
using VrT3Code.VrRuntime.Installer;
using VrT3Code.VrRuntime.OpenVr;
using VrT3Code.VrRuntime.Settings;

namespace VrT3Code.App;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        CliOptions cli = CliOptions.Parse(args);
        if (cli.ShowHelp)
        {
            DarkThemeHelper.ShowHelpDialog("VR Wrist Controller", CliOptions.UsageText);
            return 0;
        }

        if (cli.RunAutoUpdate)
        {
            InstallerWindow.ShowModal(uninstallMode: false, autoUpdateMode: true);
            return 0;
        }

        if (cli.RunUninstaller)
        {
            InstallerWindow.ShowModal(uninstallMode: true);
            return 0;
        }

        if (cli.RunInstaller || InstallEngine.IsSetupExecutableName())
        {
            InstallerWindow.ShowModal(uninstallMode: false);
            return 0;
        }

        if (cli.RegisterManifest)
        {
            string manifestPath = ServiceComposition.ResolveManifestPath();
            (bool ok, _) = VrManifestRegistrar.RegisterManifest(manifestPath, enableAutoLaunch: true);
            return ok ? 0 : 1;
        }

        AppConfig config = AppConfigLoader.Load(cli);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        using var controller = new RuntimeController(
            config,
            cli.ConfigPath,
            enableTrayUi: !cli.NoTray);

        await controller.RunAsync(cts.Token);
        return 0;
    }
}
