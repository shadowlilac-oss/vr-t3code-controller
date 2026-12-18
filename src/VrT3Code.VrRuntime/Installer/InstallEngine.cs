using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;
using VrT3Code.VrRuntime.OpenVr;

namespace VrT3Code.VrRuntime.Installer;

/// <summary>
/// Clean per-user Windows installer/uninstaller (zero UAC required).
/// Copies the self-contained binary to %LOCALAPPDATA%\Programs\VrT3CodeController,
/// writes app.vrmanifest, creates Start Menu/Desktop shortcuts, and registers Apps &amp; Features uninstall.
/// </summary>
public static class InstallEngine
{
    public const string AppDisplayName = "VR Wrist Controller";
    private const string UninstallRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VrT3CodeController";

    private const string DefaultVrManifestJson = """
        {
          "source": "builtin",
          "applications": [
            {
              "app_key": "t3code.vr.wrist.controller",
              "launch_type": "binary",
              "binary_path_windows": "VrT3CodeController.exe",
              "arguments": "--minimized",
              "is_dashboard_overlay": true,
              "strings": {
                "en_us": {
                  "name": "VR Wrist Controller",
                  "description": "SteamVR wrist overlay for monitoring and controlling T3 Code threads."
                }
              }
            }
          ]
        }
        """;

    public static string InstallDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "VrT3CodeController");

    public static string InstalledExePath => Path.Combine(InstallDirectory, "VrT3CodeController.exe");

    public static string StartMenuShortcutPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            "VR Wrist Controller.lnk");

    public static string DesktopShortcutPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "VR Wrist Controller.lnk");

    public static string AppVersion
    {
        get
        {
            Assembly? entry = Assembly.GetEntryAssembly();
            string? infoVer = entry?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer))
            {
                int plus = infoVer.IndexOf('+');
                return plus >= 0 ? infoVer[..plus] : infoVer;
            }

            Version? ver = entry?.GetName().Version;
            return ver is null ? "0.1.0" : $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public static bool IsSetupExecutableName()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
        {
            return false;
        }

        string name = Path.GetFileNameWithoutExtension(exe);
        return name.Contains("Setup", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task InstallAsync(
        bool createDesktopShortcut,
        bool registerSteamVr,
        IProgress<(int Percent, string Status)> progress)
    {
        progress.Report((10, "Closing running instances..."));
        await Task.Run(StopOtherRunningInstances);

        progress.Report((28, "Copying application files..."));
        string sourceExe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Unable to locate running installer executable.");

        Directory.CreateDirectory(InstallDirectory);
        string destExe = InstalledExePath;

        if (!string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(destExe), StringComparison.OrdinalIgnoreCase))
        {
            await Task.Run(() => File.Copy(sourceExe, destExe, overwrite: true));
        }

        progress.Report((58, "Writing SteamVR manifest..."));
        string manifestPath = Path.Combine(InstallDirectory, "app.vrmanifest");
        await File.WriteAllTextAsync(manifestPath, DefaultVrManifestJson);

        progress.Report((74, "Creating shortcuts..."));
        ShortcutHelper.CreateShortcut(
            StartMenuShortcutPath,
            destExe,
            InstallDirectory,
            "Control T3 Code threads from your wrist in SteamVR");

        if (createDesktopShortcut)
        {
            ShortcutHelper.CreateShortcut(
                DesktopShortcutPath,
                destExe,
                InstallDirectory,
                "Control T3 Code threads from your wrist in SteamVR");
        }

        progress.Report((86, "Registering Windows Apps & Features entry..."));
        RegisterUninstallEntry(destExe);

        if (registerSteamVr)
        {
            progress.Report((94, "Registering SteamVR auto-launch..."));
            _ = await Task.Run(() => VrManifestRegistrar.RegisterManifest(manifestPath, enableAutoLaunch: true));
        }

        progress.Report((100, "Installed."));
    }

    public static async Task ApplyAutoUpdateAsync(IProgress<(int Percent, string Status)> progress)
    {
        bool hadDesktopShortcut = File.Exists(DesktopShortcutPath);
        await InstallAsync(
            createDesktopShortcut: hadDesktopShortcut,
            registerSteamVr: false,
            progress: progress);
        progress.Report((100, "Restarting..."));
    }

    public static async Task UninstallAsync(IProgress<(int Percent, string Status)> progress)
    {
        progress.Report((20, "Stopping VR Wrist Controller..."));
        await Task.Run(StopOtherRunningInstances);

        progress.Report((55, "Removing shortcuts..."));
        TryDeleteFile(StartMenuShortcutPath);
        TryDeleteFile(DesktopShortcutPath);

        progress.Report((80, "Cleaning Windows registry entry..."));
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistryPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // Ignore missing or restricted key.
        }

        progress.Report((95, "Removing install folder..."));
        ScheduleDirectoryCleanup(InstallDirectory);
        progress.Report((100, "Uninstalled."));
    }

    public static void LaunchInstalledApp()
    {
        if (!File.Exists(InstalledExePath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = InstalledExePath,
            WorkingDirectory = InstallDirectory,
            UseShellExecute = true,
        });
    }

    private static void RegisterUninstallEntry(string installedExe)
    {
        using RegistryKey? key = Registry.CurrentUser.CreateSubKey(UninstallRegistryPath);
        if (key is null)
        {
            return;
        }

        long sizeKb = File.Exists(installedExe) ? new FileInfo(installedExe).Length / 1024 : 60_000;
        key.SetValue("DisplayName", AppDisplayName, RegistryValueKind.String);
        key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
        key.SetValue("Publisher", "vr-t3code-controller", RegistryValueKind.String);
        key.SetValue("InstallLocation", InstallDirectory, RegistryValueKind.String);
        key.SetValue("DisplayIcon", $"\"{installedExe}\",0", RegistryValueKind.String);
        key.SetValue("UninstallString", $"\"{installedExe}\" --uninstall", RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeKb), RegistryValueKind.DWord);
    }

    private static void StopOtherRunningInstances()
    {
        int currentPid = Environment.ProcessId;
        foreach (Process proc in Process.GetProcessesByName("VrT3CodeController"))
        {
            try
            {
                if (proc.Id != currentPid)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                }
            }
            catch
            {
                // Process already exited.
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private static void ScheduleDirectoryCleanup(string dirPath)
    {
        if (!Directory.Exists(dirPath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{dirPath}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
        catch
        {
            // Ignore cleanup scheduling errors.
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore missing or locked shortcut.
        }
    }
}
