using System.Web;

namespace VrT3Code.Protocol.Auth;

public sealed record ParsedPairingCredential(
    string ServerUrl,
    string AccessToken,
    string PairingToken);

/// <summary>
/// Parses user-pasted T3 Code credentials: full pairing URLs (http/https or t3code://pair),
/// hosted pairing URLs (?host=...#token=...), 12-char one-time pairing codes, or signed Bearer tokens.
/// </summary>
public static class PairingInputParser
{
    public static ParsedPairingCredential Parse(string? rawTokenInput, string? currentServerUrl)
    {
        string serverUrl = string.IsNullOrWhiteSpace(currentServerUrl)
            ? "http://127.0.0.1:3773"
            : currentServerUrl.Trim();
        string tokenInput = (rawTokenInput ?? string.Empty).Trim();

        // Also support users pasting a full pairing URL directly into the Server URL field.
        if (string.IsNullOrEmpty(tokenInput) && TryParsePairingUrl(serverUrl, out ParsedPairingCredential? fromUrlField))
        {
            return fromUrlField!;
        }

        if (string.IsNullOrEmpty(tokenInput))
        {
            return new ParsedPairingCredential(serverUrl, string.Empty, string.Empty);
        }

        if (TryParsePairingUrl(tokenInput, out ParsedPairingCredential? fromTokenField))
        {
            return fromTokenField!;
        }

        // T3 Code signed Bearer session tokens use "<base64url>.<signature>" with a dot separator.
        // One-time pairing codes (e.g. 12-char alphanumeric) contain no dot and must be exchanged at /oauth/token.
        if (tokenInput.Contains('.', StringComparison.Ordinal))
        {
            return new ParsedPairingCredential(serverUrl, tokenInput, string.Empty);
        }

        return new ParsedPairingCredential(serverUrl, string.Empty, tokenInput);
    }

    private static bool TryParsePairingUrl(string raw, out ParsedPairingCredential? result)
    {
        result = null;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        // Unwrap t3code://pair?pairingUrl=... or t3code-nightly://pair?pairingUrl=...
        if (uri.Scheme.StartsWith("t3code", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(uri.Host, "pair", StringComparison.OrdinalIgnoreCase))
        {
            string? inner = ReadParam(uri.Query, "pairingUrl");
            return !string.IsNullOrWhiteSpace(inner) && TryParsePairingUrl(inner, out result);
        }

        if (!uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals("ws", StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string? token = ReadParam(uri.Fragment, "token") ?? ReadParam(uri.Query, "token");
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        string? hostedTarget = ReadParam(uri.Query, "host");
        string resolvedServer = !string.IsNullOrWhiteSpace(hostedTarget)
            ? NormalizeBaseUrl(hostedTarget)
            : ToHttpOrigin(uri);

        result = new ParsedPairingCredential(resolvedServer, string.Empty, token.Trim());
        return true;
    }

    private static string NormalizeBaseUrl(string rawHost)
    {
        string trimmed = rawHost.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "https://" + trimmed;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed)
            ? ToHttpOrigin(parsed)
            : trimmed.TrimEnd('/');
    }

    private static string ToHttpOrigin(Uri uri)
    {
        string scheme = uri.Scheme.ToLowerInvariant() switch
        {
            "ws" => "http",
            "wss" => "https",
            _ => uri.Scheme.ToLowerInvariant(),
        };

        return uri.IsDefaultPort
            ? $"{scheme}://{uri.Host}"
            : $"{scheme}://{uri.Host}:{uri.Port}";
    }

    private static string? ReadParam(string queryOrFragment, string key)
    {
        if (string.IsNullOrWhiteSpace(queryOrFragment))
        {
            return null;
        }

        string trimmed = queryOrFragment.TrimStart('?', '#');
        var parsed = HttpUtility.ParseQueryString(trimmed);
        string? value = parsed[key];
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
