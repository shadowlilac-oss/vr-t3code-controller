using System.Buffers.Binary;
using VrT3Code.Audio.Capture;
using Xunit;

namespace VrT3Code.Audio.Tests;

public sealed class Pcm16ResamplerTests
{
    [Fact]
    public void DownsamplesStereo48kFloat32ToMono16kPcm16WithAccurateRms()
    {
        const int sourceFrames = 480; // 10ms at 48kHz -> 160 samples at 16kHz
        byte[] src = new byte[sourceFrames * 2 * sizeof(float)];
        for (int i = 0; i < sourceFrames; i++)
        {
            float sample = 0.5f;
            BitConverter.TryWriteBytes(src.AsSpan(i * 8, 4), sample);
            BitConverter.TryWriteBytes(src.AsSpan((i * 8) + 4, 4), sample);
        }

        byte[] pcm16 = Pcm16Resampler.ConvertFloat32ToMonoPcm16(src, 48000, 2, 16000, out float rms);
        Assert.Equal(160 * sizeof(short), pcm16.Length);
        Assert.True(rms > 0.5f);

        short midSample = BinaryPrimitives.ReadInt16LittleEndian(pcm16.AsSpan(80 * 2, 2));
        Assert.InRange(midSample, 16000, 16500);
    }
}
