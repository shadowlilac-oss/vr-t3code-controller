using System.Buffers.Binary;

namespace VrT3Code.Audio.Capture;

/// <summary>
/// Converts arbitrary-rate mono/multi-channel IEEE float32 or PCM16 audio into 16kHz mono signed PCM16
/// for T3 Code's /ws/voice endpoint, while computing normalized RMS voice level.
/// </summary>
public static class Pcm16Resampler
{
    public static byte[] ConvertFloat32ToMonoPcm16(
        ReadOnlySpan<byte> sourceBytes,
        int sourceSampleRate,
        int sourceChannels,
        int targetSampleRate,
        out float rmsLevel)
    {
        if (sourceChannels <= 0 || sourceSampleRate <= 0 || targetSampleRate <= 0)
        {
            rmsLevel = 0f;
            return Array.Empty<byte>();
        }

        int frameSizeBytes = sourceChannels * sizeof(float);
        int frameCount = sourceBytes.Length / frameSizeBytes;
        if (frameCount == 0)
        {
            rmsLevel = 0f;
            return Array.Empty<byte>();
        }

        float[] mono = new float[frameCount];
        double sumSquares = 0.0;

        for (int f = 0; f < frameCount; f++)
        {
            float sum = 0f;
            int frameOffset = f * frameSizeBytes;
            for (int c = 0; c < sourceChannels; c++)
            {
                float sample = BitConverter.ToSingle(sourceBytes.Slice(frameOffset + (c * 4), 4));
                sum += sample;
            }

            float avg = sum / sourceChannels;
            mono[f] = avg;
            sumSquares += avg * avg;
        }

        rmsLevel = Math.Clamp((float)Math.Sqrt(sumSquares / frameCount) * 3.5f, 0f, 1f);
        return ResampleMonoFloatToPcm16(mono, sourceSampleRate, targetSampleRate);
    }

    public static byte[] ConvertInt16ToMonoPcm16(
        ReadOnlySpan<byte> sourceBytes,
        int sourceSampleRate,
        int sourceChannels,
        int targetSampleRate,
        out float rmsLevel)
    {
        if (sourceChannels <= 0 || sourceSampleRate <= 0 || targetSampleRate <= 0)
        {
            rmsLevel = 0f;
            return Array.Empty<byte>();
        }

        int frameSizeBytes = sourceChannels * sizeof(short);
        int frameCount = sourceBytes.Length / frameSizeBytes;
        if (frameCount == 0)
        {
            rmsLevel = 0f;
            return Array.Empty<byte>();
        }

        float[] mono = new float[frameCount];
        double sumSquares = 0.0;

        for (int f = 0; f < frameCount; f++)
        {
            float sum = 0f;
            int frameOffset = f * frameSizeBytes;
            for (int c = 0; c < sourceChannels; c++)
            {
                short s = BinaryPrimitives.ReadInt16LittleEndian(sourceBytes.Slice(frameOffset + (c * 2), 2));
                sum += s / 32768f;
            }

            float avg = sum / sourceChannels;
            mono[f] = avg;
            sumSquares += avg * avg;
        }

        rmsLevel = Math.Clamp((float)Math.Sqrt(sumSquares / frameCount) * 3.5f, 0f, 1f);
        return ResampleMonoFloatToPcm16(mono, sourceSampleRate, targetSampleRate);
    }

    private static byte[] ResampleMonoFloatToPcm16(float[] mono, int sourceRate, int targetRate)
    {
        int outSamples = sourceRate == targetRate
            ? mono.Length
            : Math.Max(1, (int)Math.Round(mono.Length * (double)targetRate / sourceRate));

        byte[] output = new byte[outSamples * sizeof(short)];
        double ratio = (double)sourceRate / targetRate;

        for (int i = 0; i < outSamples; i++)
        {
            double srcPos = i * ratio;
            int idx0 = (int)srcPos;
            int idx1 = Math.Min(idx0 + 1, mono.Length - 1);
            float frac = (float)(srcPos - idx0);
            float sample = idx0 < mono.Length
                ? mono[idx0] + ((mono[idx1] - mono[idx0]) * frac)
                : 0f;

            float clamped = Math.Clamp(sample, -1f, 1f);
            short pcm = (short)Math.Round(clamped * 32767f);
            BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(i * 2, 2), pcm);
        }

        return output;
    }
}
