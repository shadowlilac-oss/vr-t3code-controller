using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace VrT3Code.Protocol.Auth;

/// <summary>
/// Handles T3 Code environment discovery, RFC 8693 pairing token exchange,
/// session verification, and short-lived WebSocket/media tickets.
/// </summary>
public sealed class T3AuthClient : IDisposable
{
    public const string OrchestrationProtocolHeader = "x-t3-orchestration-protocol";
    private const string TokenExchangeGrantType = "urn:ietf:params:oauth:grant-type:token-exchange";
    private const string BootstrapTokenType = "urn:t3:params:oauth:token-type:environment-bootstrap";
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    private readonly T3ConnectionConfig _config;
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private T3AuthSession? _session;

    public T3AuthClient(T3ConnectionConfig config, HttpClient? httpClient = null)
    {
        _config = config;
        if (httpClient is null)
        {
            _http = new HttpClient { Timeout = config.EffectiveHttpTimeout };
            _ownsHttpClient = true;
        }
        else
        {
            _http = httpClient;
            _ownsHttpClient = false;
        }
    }

    public event Action<string>? AccessTokenExchanged;

    public T3AuthSession? CurrentSession => _session;

    public T3ConnectionConfig Config => _config;

    public async Task<T3AuthSession> EnsureAuthenticatedAsync(CancellationToken cancellationToken)
    {
        T3EnvironmentInfo env = await DiscoverEnvironmentAsync(cancellationToken);
        string? token = !string.IsNullOrWhiteSpace(_session?.AccessToken)
            ? _session.AccessToken
            : (string.IsNullOrWhiteSpace(_config.AccessToken) ? null : _config.AccessToken.Trim());

        if (string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(_config.PairingToken))
        {
            token = await ExchangeBootstrapTokenAsync(_config.PairingToken.Trim(), cancellationToken);
            if (!string.IsNullOrWhiteSpace(token))
            {
                AccessTokenExchanged?.Invoke(token);
            }
        }

        bool authenticated = await CheckSessionAsync(token, cancellationToken);

        // If a one-time pairing code was placed in AccessToken directly, exchange it automatically.
        if (!authenticated && !string.IsNullOrWhiteSpace(token) && !token.Contains('.', StringComparison.Ordinal))
        {
            string? exchanged = await ExchangeBootstrapTokenAsync(token, cancellationToken);
            if (!string.IsNullOrWhiteSpace(exchanged))
            {
                token = exchanged;
                authenticated = await CheckSessionAsync(token, cancellationToken);
                AccessTokenExchanged?.Invoke(token);
            }
        }

        _session = new T3AuthSession(token, authenticated, env, DateTimeOffset.UtcNow);
        return _session;
    }

    public async Task<string?> RequestWebSocketTicketAsync(bool mediaScope, CancellationToken cancellationToken)
    {
        string[] paths = mediaScope
            ? new[] { "/api/auth/websocket-ticket/media" }
            : new[] { "/api/auth/websocket-ticket/rpc", "/api/auth/websocket-ticket" };

        foreach (string path in paths)
        {
            using var request = CreateRequest(HttpMethod.Post, path, _session?.AccessToken ?? _config.AccessToken);
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;

            if (root.TryGetProperty("ticket", out JsonElement ticketEl) && ticketEl.ValueKind == JsonValueKind.String)
            {
                return ticketEl.GetString();
            }

            if (root.TryGetProperty("wsTicket", out JsonElement wsTicketEl) && wsTicketEl.ValueKind == JsonValueKind.String)
            {
                return wsTicketEl.GetString();
            }
        }

        return null;
    }

    public HttpRequestMessage CreateAuthenticatedRequest(HttpMethod method, string relativePath)
    {
        return CreateRequest(method, relativePath, _session?.AccessToken ?? _config.AccessToken);
    }

    public HttpClient HttpClient => _http;

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }

    private async Task<T3EnvironmentInfo> DiscoverEnvironmentAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = CreateRequest(HttpMethod.Get, "/.well-known/t3/environment", _config.AccessToken);
            using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                string body = await response.Content.ReadAsStringAsync(cancellationToken);
                using JsonDocument doc = JsonDocument.Parse(body);
                JsonElement root = doc.RootElement;
                string id = ReadString(root, "environmentId") ?? ReadString(root, "id") ?? "local";
                string label = ReadString(root, "label") ?? ReadString(root, "name") ?? _config.ServerUrl.Host;
                string? version = ReadString(root, "version");
                return new T3EnvironmentInfo(id, label, version);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Fall through to default host identity when discovery endpoint is unreachable.
        }

        return new T3EnvironmentInfo("local", _config.ServerUrl.Host, null);
    }

    private async Task<string?> ExchangeBootstrapTokenAsync(string pairingToken, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "/oauth/token", null);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = TokenExchangeGrantType,
            ["subject_token"] = pairingToken,
            ["subject_token_type"] = BootstrapTokenType,
            ["requested_token_type"] = AccessTokenType,
            ["client_label"] = "VR Wrist Controller",
            ["client_device_type"] = "desktop",
        });

        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        using JsonDocument doc = JsonDocument.Parse(body);
        return ReadString(doc.RootElement, "access_token");
    }

    private async Task<bool> CheckSessionAsync(string? token, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, "/api/auth/session", token);
        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return false;
        }

        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("authenticated", out JsonElement authEl) &&
            (authEl.ValueKind == JsonValueKind.True || authEl.ValueKind == JsonValueKind.False))
        {
            return authEl.GetBoolean();
        }

        return true;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativePath, string? bearerToken)
    {
        var req = new HttpRequestMessage(method, _config.BuildHttpUri(relativePath));
        req.Headers.Add(OrchestrationProtocolHeader, _config.OrchestrationProtocolVersion.ToString());
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        return req;
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(propertyName, out JsonElement value) &&
            value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }
}
