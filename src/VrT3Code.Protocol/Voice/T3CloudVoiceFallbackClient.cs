using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using VrT3Code.Domain.Models;
using VrT3Code.Protocol.Auth;

namespace VrT3Code.Protocol.Voice;

/// <summary>
/// Queries T3 Code's /api/voice/status and /api/voice/cloud/keys, and uploads WAV audio strictly
/// through T3 Code's /api/voice/transcribe or /api/voice/cloud/:provider/transcribe endpoints.
/// </summary>
public sealed class T3CloudVoiceFallbackClient
{
    public const string DefaultOpenRouterModel = "openai/whisper-large-v3-turbo";

    private readonly T3AuthClient _authClient;

    public T3CloudVoiceFallbackClient(T3AuthClient authClient)
    {
        _authClient = authClient;
    }

    public async Task<VoiceServiceStatus> CheckStatusAsync(CancellationToken cancellationToken)
    {
        bool envAvailable = false;
        bool supportsStreaming = false;
        string? providerLabel = null;
        string? reason = null;

        try
        {
            using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Get, "/api/voice/status");
            using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
            if (resp.IsSuccessStatusCode)
            {
                string body = await resp.Content.ReadAsStringAsync(cancellationToken);
                using JsonDocument doc = JsonDocument.Parse(body);
                JsonElement root = doc.RootElement;

                envAvailable = ReadBool(root, "available", "enabled", "ready") ?? true;
                supportsStreaming = ReadBool(root, "streaming") ?? true;
                providerLabel = ReadString(root, "provider", "model") ?? "T3 Code Server";
                reason = ReadString(root, "reason", "error");
            }
            else
            {
                reason = $"Voice status HTTP {(int)resp.StatusCode}";
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            reason = ex.Message;
        }

        IReadOnlyList<T3VoiceProviderOption> providers = await FetchAvailableProvidersAsync(envAvailable, cancellationToken);
        bool anyAvailable = envAvailable || providers.Any(p => p.IsConfigured);

        return new VoiceServiceStatus(
            anyAvailable,
            supportsStreaming,
            providerLabel ?? "T3 Code Voice",
            anyAvailable ? null : reason,
            providers);
    }

    public async Task<IReadOnlyList<T3VoiceProviderOption>> FetchAvailableProvidersAsync(
        bool environmentReady,
        CancellationToken cancellationToken)
    {
        var list = new List<T3VoiceProviderOption>
        {
            new(
                T3VoiceProviderKind.Environment,
                T3VoiceProviderParser.ToId(T3VoiceProviderKind.Environment),
                T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Environment),
                environmentReady),
        };

        try
        {
            using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Get, "/api/voice/cloud/keys");
            using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
            if (resp.IsSuccessStatusCode)
            {
                string body = await resp.Content.ReadAsStringAsync(cancellationToken);
                using JsonDocument doc = JsonDocument.Parse(body);
                JsonElement root = doc.RootElement;

                AddCloudOption(list, T3VoiceProviderKind.OpenAi, ReadBool(root, "openai") ?? false);
                AddCloudOption(list, T3VoiceProviderKind.Xai, ReadBool(root, "xai") ?? false);
                AddCloudOption(list, T3VoiceProviderKind.OpenRouter, ReadBool(root, "openrouter") ?? false);
                AddCloudOption(list, T3VoiceProviderKind.ElevenLabs, ReadBool(root, "elevenlabs") ?? false);
                return list;
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Fall through with unconfigured cloud markers if endpoint is absent on older servers.
        }

        AddCloudOption(list, T3VoiceProviderKind.OpenAi, false);
        AddCloudOption(list, T3VoiceProviderKind.Xai, false);
        AddCloudOption(list, T3VoiceProviderKind.OpenRouter, false);
        AddCloudOption(list, T3VoiceProviderKind.ElevenLabs, false);
        return list;
    }

    public async Task<string> TranscribePcm16ViaT3HttpAsync(
        byte[] pcm16MonoBytes,
        int sampleRateHz,
        T3VoiceProviderKind provider,
        string? openRouterModel,
        CancellationToken cancellationToken)
    {
        byte[] wavBytes = EncodeMonoPcm16Wav(pcm16MonoBytes, sampleRateHz);

        if (provider != T3VoiceProviderKind.Environment)
        {
            string slug = T3VoiceProviderParser.ToId(provider);
            string path = provider == T3VoiceProviderKind.OpenRouter
                ? $"/api/voice/cloud/{slug}/transcribe?model={Uri.EscapeDataString(string.IsNullOrWhiteSpace(openRouterModel) ? DefaultOpenRouterModel : openRouterModel)}"
                : $"/api/voice/cloud/{slug}/transcribe";

            using HttpRequestMessage cloudReq = _authClient.CreateAuthenticatedRequest(HttpMethod.Post, path);
            cloudReq.Content = new ByteArrayContent(wavBytes);
            cloudReq.Content.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");

            using HttpResponseMessage cloudResp = await _authClient.HttpClient.SendAsync(cloudReq, cancellationToken);
            cloudResp.EnsureSuccessStatusCode();
            return await ParseTranscriptionTextAsync(cloudResp, cancellationToken);
        }

        using var form = new MultipartFormDataContent();
        using var audioContent = new ByteArrayContent(wavBytes);
        audioContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audioContent, "audio", "vr-dictation.wav");

        using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Post, "/api/voice/transcribe");
        req.Content = form;

        using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
        resp.EnsureSuccessStatusCode();
        return await ParseTranscriptionTextAsync(resp, cancellationToken);
    }

    public static byte[] EncodeMonoPcm16Wav(ReadOnlySpan<byte> pcm16Bytes, int sampleRateHz)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        int byteRate = sampleRateHz * channels * (bitsPerSample / 8);
        short blockAlign = (short)(channels * (bitsPerSample / 8));
        int dataSize = pcm16Bytes.Length;

        byte[] wav = new byte[44 + dataSize];
        using var ms = new MemoryStream(wav);
        using var writer = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRateHz);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataSize);
        writer.Write(pcm16Bytes);
        writer.Flush();

        return wav;
    }

    private static async Task<string> ParseTranscriptionTextAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        string body = await resp.Content.ReadAsStringAsync(ct);
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("text", out JsonElement textEl) && textEl.ValueKind == JsonValueKind.String)
        {
            return textEl.GetString()?.Trim() ?? string.Empty;
        }

        return string.Empty;
    }

    private static void AddCloudOption(List<T3VoiceProviderOption> list, T3VoiceProviderKind kind, bool configured)
    {
        list.Add(new T3VoiceProviderOption(
            kind,
            T3VoiceProviderParser.ToId(kind),
            T3VoiceProviderParser.ToDisplayName(kind),
            configured));
    }

    private static bool? ReadBool(JsonElement root, params string[] names)
    {
        foreach (string name in names)
        {
            if (root.TryGetProperty(name, out JsonElement el) &&
                (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
            {
                return el.GetBoolean();
            }
        }

        return null;
    }

    private static string? ReadString(JsonElement root, params string[] names)
    {
        foreach (string name in names)
        {
            if (root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String)
            {
                return el.GetString();
            }
        }

        return null;
    }
}
