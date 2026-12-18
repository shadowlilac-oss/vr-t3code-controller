using System.IO;
using System.Text.Json;

namespace VrT3Code.App.Configuration;

public static class AppConfigLoader
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string GetDefaultUserConfigPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VrT3CodeController",
            "config.json");

    public static void Save(AppConfig config, string? explicitPath = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(explicitPath)
            ? GetDefaultUserConfigPath()
            : explicitPath;

        string? directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(config, WriteOptions);
        File.WriteAllText(targetPath, json);
    }

    public static AppConfig Load(CliOptions cli)
    {
        AppConfig config = LoadFromDisk(cli.ConfigPath) ?? new AppConfig();

        string? envUrl = Environment.GetEnvironmentVariable("T3_SERVER_URL");
        string? envToken = Environment.GetEnvironmentVariable("T3_ACCESS_TOKEN");
        string? envPair = Environment.GetEnvironmentVariable("T3_PAIRING_TOKEN");

        if (!string.IsNullOrWhiteSpace(envUrl))
        {
            config.ServerUrl = envUrl.Trim();
        }

        if (!string.IsNullOrWhiteSpace(envToken))
        {
            config.AccessToken = envToken.Trim();
        }

        if (!string.IsNullOrWhiteSpace(envPair))
        {
            config.PairingToken = envPair.Trim();
        }

        if (!string.IsNullOrWhiteSpace(cli.ServerUrl))
        {
            config.ServerUrl = cli.ServerUrl.Trim();
        }

        if (!string.IsNullOrWhiteSpace(cli.AccessToken))
        {
            config.AccessToken = cli.AccessToken.Trim();
        }

        if (!string.IsNullOrWhiteSpace(cli.PairingToken))
        {
            config.PairingToken = cli.PairingToken.Trim();
        }

        if (cli.DemoMode.HasValue)
        {
            config.DemoMode = cli.DemoMode.Value;
        }

        if (cli.DesktopPreview.HasValue)
        {
            config.DesktopPreview = cli.DesktopPreview.Value;
        }

        if (cli.StartMinimized.HasValue)
        {
            config.StartMinimized = cli.StartMinimized.Value;
        }

        if (!string.IsNullOrWhiteSpace(cli.Hand))
        {
            config.Wrist.Hand = cli.Hand.Trim();
        }

        return config;
    }

    private static AppConfig? LoadFromDisk(string? explicitPath)
    {
        string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        string[] candidates =
        {
            explicitPath ?? string.Empty,
            GetDefaultUserConfigPath(),
            Path.Combine(exeDir, "config.json"),
            Path.Combine(AppContext.BaseDirectory, "config.json"),
        };

        foreach (string path in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                continue;
            }

            try
            {
                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<AppConfig>(json, ReadOptions);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }
}
