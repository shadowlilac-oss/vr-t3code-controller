namespace VrT3Code.Protocol.Auth;

public sealed record T3ConnectionConfig(
    Uri ServerUrl,
    string? AccessToken = null,
    string? PairingToken = null,
    int OrchestrationProtocolVersion = 2,
    TimeSpan? HttpTimeout = null)
{
    public TimeSpan EffectiveHttpTimeout => HttpTimeout ?? TimeSpan.FromSeconds(15);

    public Uri BuildHttpUri(string relativePath)
    {
        string baseStr = ServerUrl.ToString().TrimEnd('/');
        string rel = relativePath.StartsWith('/') ? relativePath : "/" + relativePath;
        return new Uri(baseStr + rel, UriKind.Absolute);
    }

    public Uri BuildWebSocketUri(string relativePathWithQuery)
    {
        var builder = new UriBuilder(BuildHttpUri(relativePathWithQuery))
        {
            Scheme = ServerUrl.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws",
        };

        return builder.Uri;
    }
}
