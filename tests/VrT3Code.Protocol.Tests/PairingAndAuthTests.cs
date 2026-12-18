using System.Net;
using System.Text;
using VrT3Code.Protocol.Auth;
using Xunit;

namespace VrT3Code.Protocol.Tests;

public sealed class PairingAndAuthTests
{
    [Fact]
    public void ParsesDirectDesktopPairingUrlAndExtractsOriginAndToken()
    {
        ParsedPairingCredential parsed = PairingInputParser.Parse(
            "http://127.0.0.1:3773/pair#token=Q8RZ3NWD5KTC",
            "http://127.0.0.1:9999");

        Assert.Equal("http://127.0.0.1:3773", parsed.ServerUrl);
        Assert.Equal("Q8RZ3NWD5KTC", parsed.PairingToken);
        Assert.Equal(string.Empty, parsed.AccessToken);
    }

    [Fact]
    public void ParsesAppDeepLinkPairingUrl()
    {
        ParsedPairingCredential parsed = PairingInputParser.Parse(
            "t3code://pair?pairingUrl=http%3A%2F%2F127.0.0.1%3A3773%2Fpair%23token%3DABCD2345EFGH",
            "http://127.0.0.1:3773");

        Assert.Equal("http://127.0.0.1:3773", parsed.ServerUrl);
        Assert.Equal("ABCD2345EFGH", parsed.PairingToken);
        Assert.Equal(string.Empty, parsed.AccessToken);
    }

    [Fact]
    public void ParsesHostedPairingUrlWithHostParam()
    {
        ParsedPairingCredential parsed = PairingInputParser.Parse(
            "https://app.t3.codes/pair?host=https%3A%2F%2Fdev.ts.net%3A8443#token=ZXCV6789BNMK",
            "http://127.0.0.1:3773");

        Assert.Equal("https://dev.ts.net:8443", parsed.ServerUrl);
        Assert.Equal("ZXCV6789BNMK", parsed.PairingToken);
        Assert.Equal(string.Empty, parsed.AccessToken);
    }

    [Fact]
    public void ClassifiesTwelveCharPairingCodeVsSignedBearerToken()
    {
        ParsedPairingCredential pairing = PairingInputParser.Parse("Q8RZ3NWD5KTC", "http://127.0.0.1:3773");
        Assert.Equal("Q8RZ3NWD5KTC", pairing.PairingToken);
        Assert.Equal(string.Empty, pairing.AccessToken);

        ParsedPairingCredential bearer = PairingInputParser.Parse("eyJzdWIiOiJ1c2VyIn0.signature123", "http://127.0.0.1:3773");
        Assert.Equal("eyJzdWIiOiJ1c2VyIn0.signature123", bearer.AccessToken);
        Assert.Equal(string.Empty, bearer.PairingToken);
    }

    [Fact]
    public async Task TokenExchangeUsesRfc8693IetfAccessTokenTypeAndEmitsExchangedToken()
    {
        string? capturedTokenForm = null;
        var handler = new StubHttpHandler(async req =>
        {
            string path = req.RequestUri!.AbsolutePath;
            if (path == "/.well-known/t3/environment")
            {
                return JsonResponse("""{"environmentId":"env_local","label":"desktop"}""");
            }

            if (path == "/oauth/token")
            {
                capturedTokenForm = await req.Content!.ReadAsStringAsync();
                return JsonResponse("""{"access_token":"payloadPart.sigPart","token_type":"Bearer","expires_in":2592000}""");
            }

            if (path == "/api/auth/session")
            {
                bool hasBearer = req.Headers.Authorization?.Scheme == "Bearer" &&
                                 req.Headers.Authorization?.Parameter == "payloadPart.sigPart";
                return JsonResponse(hasBearer ? """{"authenticated":true}""" : """{"authenticated":false}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var cfg = new T3ConnectionConfig(new Uri("http://127.0.0.1:3773"), AccessToken: null, PairingToken: "Q8RZ3NWD5KTC");
        using var client = new T3AuthClient(cfg, http);

        string? persistedToken = null;
        client.AccessTokenExchanged += token => persistedToken = token;

        T3AuthSession session = await client.EnsureAuthenticatedAsync(CancellationToken.None);

        Assert.True(session.IsAuthenticated);
        Assert.Equal("payloadPart.sigPart", session.AccessToken);
        Assert.Equal("payloadPart.sigPart", persistedToken);
        Assert.NotNull(capturedTokenForm);
        Assert.Contains("requested_token_type=urn%3Aietf%3Aparams%3Aoauth%3Atoken-type%3Aaccess_token", capturedTokenForm, StringComparison.Ordinal);
        Assert.Contains("subject_token=Q8RZ3NWD5KTC", capturedTokenForm, StringComparison.Ordinal);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request);
    }
}
