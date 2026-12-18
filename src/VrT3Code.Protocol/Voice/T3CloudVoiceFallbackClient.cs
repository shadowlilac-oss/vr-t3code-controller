using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using VrT3Code.Domain.Models;
using VrT3Code.Protocol.Auth;

namespace VrT3Code.Protocol.Voice;

/// <summary>
/// Queries T3 Code's /api/voice/status and uploads WAV audio strictly to T3 Code's /api/voice/transcribe
/// when live WebSocket streaming (/ws/voice) is not supported by the active T3 Code voice backend.
/// </summary>
public sealed class T3CloudVoiceFallbackClient
{
    private readonly T3AuthClient _authClient;

    public T3CloudVoiceFallbackClient(T3AuthClient authClient)
    {
        _authClient = authClient;
    }

    public async Task<VoiceServiceStatus> CheckStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Get, "/api/voice/status");
            using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new VoiceServiceStatus(false, false, null, $"Voice status HTTP {(int)resp.StatusCode}");
            }

            string body = await resp.Content.ReadAsStringAsync(cancellationToken);
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;

            bool available = true;
            if (root.TryGetProperty("available", out JsonElement availEl) &&
                (availEl.ValueKind == JsonValueKind.True || availEl.ValueKind == JsonValueKind.False))
            {
                available = availEl.GetBoolean();
            }
            else if (root.TryGetProperty("enabled", out JsonElement enEl) &&
                     (enEl.ValueKind == JsonValueKind.True || enEl.ValueKind == JsonValueKind.False))
            {
                available = enEl.GetBoolean();
            }

            bool streaming = true;
            if (root.TryGetProperty("streaming", out JsonElement stEl) &&
                (stEl.ValueKind == JsonValueKind.True || stEl.ValueKind == JsonValueKind.False))
            {
                streaming = stEl.GetBoolean();
            }

            string? providerLabel = root.TryGetProperty("provider", out JsonElement provEl) && provEl.ValueKind == JsonValueKind.String
                ? provEl.GetString()
                : "T3 Code Voice";

            string? reason = root.TryGetProperty("reason", out JsonElement reasonEl) && reasonEl.ValueKind == JsonValueKind.String
                ? reasonEl.GetString()
                : null;

            return new VoiceServiceStatus(available, streaming, providerLabel, reason);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new VoiceServiceStatus(false, false, null, ex.Message);
        }
    }

    public async Task<string> TranscribePcm16ViaT3HttpAsync(
        byte[] pcm16MonoBytes,
        int sampleRateHz,
        CancellationToken cancellationToken)
    {
        byte[] wavBytes = EncodeMonoPcm16Wav(pcm16MonoBytes, sampleRateHz);

        using var form = new MultipartFormDataContent();
        using var audioContent = new ByteArrayContent(wavBytes);
        audioContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audioContent, "audio", "vr-dictation.wav");

        using HttpRequestMessage req = _authClient.CreateAuthenticatedRequest(HttpMethod.Post, "/api/voice/transcribe");
        req.Content = form;

        using HttpResponseMessage resp = await _authClient.HttpClient.SendAsync(req, cancellationToken);
        resp.EnsureSuccessStatusCode();

        string body = await resp.Content.ReadAsStringAsync(cancellationToken);
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("text", out JsonElement textEl) && textEl.ValueKind == JsonValueKind.String)
        {
            return textEl.GetString()?.Trim() ?? string.Empty;
        }

        return string.Empty;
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
        writer.Write((short)1); // PCM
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
}
