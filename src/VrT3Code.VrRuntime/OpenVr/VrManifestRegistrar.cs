using System.IO;
using Valve.VR;

namespace VrT3Code.VrRuntime.OpenVr;

/// <summary>
/// Registers app.vrmanifest with SteamVR so the wrist overlay can auto-launch alongside SteamVR.
/// </summary>
public static class VrManifestRegistrar
{
    public const string ApplicationKey = "vr.t3code.controller";

    public static (bool Success, string Message) RegisterManifest(string manifestFullPath, bool enableAutoLaunch = true)
    {
        if (!File.Exists(manifestFullPath))
        {
            return (false, $"VR manifest not found at: {manifestFullPath}");
        }

        if (!OpenVrOverlayHost.TryInitializeOpenVr(out string? initError))
        {
            return (false, $"Could not connect to SteamVR: {initError}");
        }

        try
        {
            CVRApplications? apps = Valve.VR.OpenVR.Applications;
            if (apps is null)
            {
                return (false, "SteamVR Applications API unavailable.");
            }

            EVRApplicationError addErr = apps.AddApplicationManifest(manifestFullPath, bTemporary: false);
            if (addErr != EVRApplicationError.None)
            {
                return (false, $"AddApplicationManifest failed: {addErr}");
            }

            EVRApplicationError launchErr = apps.SetApplicationAutoLaunch(ApplicationKey, enableAutoLaunch);
            if (launchErr != EVRApplicationError.None)
            {
                return (false, $"Manifest registered, but SetApplicationAutoLaunch failed: {launchErr}");
            }

            return (true, $"Registered '{manifestFullPath}' with SteamVR (auto-launch: {enableAutoLaunch}).");
        }
        finally
        {
            Valve.VR.OpenVR.Shutdown();
        }
    }
}
