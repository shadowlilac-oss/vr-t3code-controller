using VrT3Code.App.Configuration;
using VrT3Code.App.Controller;
using VrT3Code.VrRuntime.OpenVr;

namespace VrT3Code.App;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        CliOptions cli = CliOptions.Parse(args);
        if (cli.ShowHelp)
        {
            Console.WriteLine(CliOptions.UsageText);
            return 0;
        }

        if (cli.RegisterManifest)
        {
            string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            string manifestPath = Path.Combine(exeDir, "app.vrmanifest");
            if (!File.Exists(manifestPath))
            {
                manifestPath = Path.Combine(AppContext.BaseDirectory, "app.vrmanifest");
            }

            (bool ok, string msg) = VrManifestRegistrar.RegisterManifest(manifestPath, enableAutoLaunch: true);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        AppConfig config = AppConfigLoader.Load(cli);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        await using OverlayApplicationLoop app = ServiceComposition.CreateApplication(config);
        Console.WriteLine(config.DemoMode
            ? "[VrT3Code] Starting in Demo simulation mode."
            : $"[VrT3Code] Connecting strictly to T3 Code server at {config.ServerUrl}");

        await app.RunAsync(cts.Token);
        return 0;
    }
}
