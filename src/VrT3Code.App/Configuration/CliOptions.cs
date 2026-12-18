namespace VrT3Code.App.Configuration;

public sealed record CliOptions(
    string? ConfigPath,
    string? ServerUrl,
    string? AccessToken,
    string? PairingToken,
    bool? DemoMode,
    bool? DesktopPreview,
    string? Hand,
    bool RegisterManifest,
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
        bool registerManifest = false;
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
                case "--register-manifest":
                    registerManifest = true;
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
            registerManifest,
            showHelp);
    }

    public static string UsageText =>
        """
        VrT3CodeController is a SteamVR wrist overlay for T3 Code.

        Usage:
          VrT3CodeController.exe [options]

        Options:
          --server <url>        T3 Code server base URL (default: http://127.0.0.1:3773)
          --token <token>       T3 Code Bearer access token
          --pair <token>        T3 Code bootstrap pairing token (exchanged via /oauth/token)
          --config <path>       Path to JSON config file
          --hand <left|right>   Wrist anchor hand (default: left)
          --desktop             Run in interactive desktop preview window instead of SteamVR
          --demo                Run offline T3 Code simulation without a live T3 Code server
          --register-manifest   Register app.vrmanifest with SteamVR for auto-launch and exit
          -h, --help            Show this help message
        """;
}
