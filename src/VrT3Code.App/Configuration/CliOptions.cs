namespace VrT3Code.App.Configuration;

public sealed record CliOptions(
    string? ConfigPath,
    string? ServerUrl,
    string? AccessToken,
    string? PairingToken,
    bool? DemoMode,
    bool? DesktopPreview,
    string? Hand,
    bool? StartMinimized,
    bool NoTray,
    bool RegisterManifest,
    bool RunInstaller,
    bool RunUninstaller,
    bool RunAutoUpdate,
    bool ShowHelp)
{
    public static CliOptions Parse(string[] args)
    {
        string? configPath = null;
        string? serverUrl = null;
        string? accessToken = null;
        string? pairingToken = null;
        bool? demoMode = null;
        bool? desktopPreview = null;
        string? hand = null;
        bool? startMinimized = null;
        bool noTray = false;
        bool registerManifest = false;
        bool runInstaller = false;
        bool runUninstaller = false;
        bool runAutoUpdate = false;
        bool showHelp = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                    showHelp = true;
                    break;
                case "--demo":
                    demoMode = true;
                    break;
                case "--desktop":
                    desktopPreview = true;
                    break;
                case "--vr":
                    desktopPreview = false;
                    break;
                case "--minimized":
                    startMinimized = true;
                    break;
                case "--no-tray":
                    noTray = true;
                    break;
                case "--register-manifest":
                    registerManifest = true;
                    break;
                case "--install":
                    runInstaller = true;
                    break;
                case "--uninstall":
                    runUninstaller = true;
                    break;
                case "--apply-update":
                    runAutoUpdate = true;
                    break;
                case "--config" when i + 1 < args.Length:
                    configPath = args[++i];
                    break;
                case "--server" when i + 1 < args.Length:
                    serverUrl = args[++i];
                    break;
                case "--token" when i + 1 < args.Length:
                    accessToken = args[++i];
                    break;
                case "--pair" when i + 1 < args.Length:
                    pairingToken = args[++i];
                    break;
                case "--hand" when i + 1 < args.Length:
                    hand = args[++i];
                    break;
            }
        }

        return new CliOptions(
            configPath,
            serverUrl,
            accessToken,
            pairingToken,
            demoMode,
            desktopPreview,
            hand,
            startMinimized,
            noTray,
            registerManifest,
            runInstaller,
            runUninstaller,
            runAutoUpdate,
            showHelp);
    }

    public static string UsageText =>
        """
        VR Wrist Controller (SteamVR overlay for T3 Code)

        Normal launch opens the dark Settings window and system tray icon.

        Optional command-line flags:
          --server <url>        T3 Code server base URL (default: http://127.0.0.1:3773)
          --token <token>       T3 Code Bearer access token
          --pair <token>        T3 Code bootstrap pairing token (exchanged via /oauth/token)
          --config <path>       Path to JSON config file
          --hand <left|right>   Wrist anchor hand (default: left)
          --desktop             Open the interactive desktop preview window immediately
          --demo                Start with offline demo threads instead of a live T3 Code server
          --minimized           Start minimized in the Windows system tray
          --no-tray             Run without the Settings window and system tray
          --register-manifest   Register app.vrmanifest with SteamVR for auto-launch and exit
          -h, --help            Show this help message
        """;
}
