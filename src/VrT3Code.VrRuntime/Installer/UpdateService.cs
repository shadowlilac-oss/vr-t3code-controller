using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace VrT3Code.VrRuntime.Installer;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? SetupDownloadUrl,
    string? ReleasePageUrl,
    string Message);

/// <summary>
/// Checks GitHub Releases for newer versions of VR Wrist Controller and downloads
/// the signed-off Setup executable to launch an in-place per-user update.
/// </summary>
public static class UpdateService
{
    public const string LatestReleaseApiUrl =
        "https://api.github.com/repos/shadowlilac-oss/vr-t3code-controller/releases/latest";

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        string current = InstallEngine.AppVersion;
        using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        using HttpResponseMessage resp = await SharedHttp.SendAsync(req, cancellationToken);
        resp.EnsureSuccessStatusCode();

        string json = await resp.Content.ReadAsStringAsync(cancellationToken);
        return ParseLatestReleaseJson(json, current);
    }

    public static UpdateCheckResult ParseLatestReleaseJson(string json, string currentVersion)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string tagName = ReadString(root, "tag_name") ?? string.Empty;
        string latest = NormalizeVersion(tagName);
        string? htmlUrl = ReadString(root, "html_url");
        string? setupUrl = FindSetupAssetUrl(root);

        if (string.IsNullOrEmpty(latest))
        {
            return new UpdateCheckResult(false, currentVersion, currentVersion, null, htmlUrl, "Could not read latest release version.");
        }

        bool isNewer = IsNewerVersion(latest, currentVersion);
        if (!isNewer)
        {
            return new UpdateCheckResult(
                false,
                currentVersion,
                latest,
                setupUrl,
                htmlUrl,
                $"Up to date (v{currentVersion}).");
        }

        return new UpdateCheckResult(
            true,
            currentVersion,
            latest,
            setupUrl,
            htmlUrl,
            $"Update available: v{latest} (current v{currentVersion}).");
    }

    public static async Task<string> DownloadSetupAsync(
        string downloadUrl,
        string version,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string safeVer = NormalizeVersion(version);
        if (string.IsNullOrEmpty(safeVer))
        {
            safeVer = "latest";
        }

        string destPath = Path.Combine(
            Path.GetTempPath(),
            $"VrT3CodeController-Setup-v{safeVer}-win-x64.exe");

        using HttpResponseMessage resp = await SharedHttp.GetAsync(
            downloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        resp.EnsureSuccessStatusCode();

        long? totalBytes = resp.Content.Headers.ContentLength;
        await using Stream input = await resp.Content.ReadAsStreamAsync(cancellationToken);
        await using FileStream output = File.Create(destPath);

        byte[] buffer = new byte[81920];
        long downloaded = 0;
        int lastReportedPct = -1;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            downloaded += read;

            if (totalBytes is > 0)
            {
                int pct = (int)Math.Clamp((downloaded * 100L) / totalBytes.Value, 0, 100);
                if (pct != lastReportedPct)
                {
                    lastReportedPct = pct;
                    progress?.Report(pct);
                }
            }
        }

        progress?.Report(100);
        return destPath;
    }

    public static void LaunchSilentUpdate(string setupExePath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = setupExePath,
            Arguments = "--apply-update",
            UseShellExecute = true,
        });
    }

    public static bool IsNewerVersion(string candidateVersion, string currentVersion)
    {
        string normCandidate = NormalizeVersion(candidateVersion);
        string normCurrent = NormalizeVersion(currentVersion);

        if (Version.TryParse(normCandidate, out Version? cand) &&
            Version.TryParse(normCurrent, out Version? curr))
        {
            return NormalizeThreePart(cand) > NormalizeThreePart(curr);
        }

        return false;
    }

    private static Version NormalizeThreePart(Version v) =>
        new(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));

    private static string NormalizeVersion(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        int plusIdx = trimmed.IndexOf('+');
        if (plusIdx >= 0)
        {
            trimmed = trimmed[..plusIdx];
        }

        int dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
        {
            trimmed = trimmed[..dashIdx];
        }

        return trimmed.Trim();
    }

    private static string? FindSetupAssetUrl(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string? name = ReadString(asset, "name");
            string? url = ReadString(asset, "browser_download_url");
            if (!string.IsNullOrEmpty(name) &&
                !string.IsNullOrEmpty(url) &&
                name.Contains("Setup", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }
        }

        return null;
    }

    private static string? ReadString(JsonElement element, string property)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(property, out JsonElement val) &&
            val.ValueKind == JsonValueKind.String)
        {
            return val.GetString();
        }

        return null;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("vr-t3code-controller", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
