using System.Buffers.Binary;
using System.Text;

namespace VrT3Code.Audio.Osc;

public readonly record struct OscMessage(string Address, bool? BoolValue, int? IntValue, float? FloatValue);

/// <summary>
/// Minimal, zero-dependency OSC 1.0 encoder and decoder for VRChat /input/Voice and /avatar/parameters/MuteSelf.
/// </summary>
public static class OscPacketCodec
{
    public static byte[] EncodeInt(string address, int value)
    {
        using var ms = new MemoryStream(64);
        WritePaddedString(ms, address);
        WritePaddedString(ms, ",i");
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buf, value);
        ms.Write(buf);
        return ms.ToArray();
    }

    public static byte[] EncodeBool(string address, bool value)
    {
        using var ms = new MemoryStream(64);
        WritePaddedString(ms, address);
        WritePaddedString(ms, value ? ",T" : ",F");
        return ms.ToArray();
    }

    public static bool TryDecodeSingle(ReadOnlySpan<byte> packet, out OscMessage message)
    {
        message = default;
        if (packet.Length < 8 || packet[0] != (byte)'/')
        {
            return false;
        }

        int offset = 0;
        if (!TryReadPaddedString(packet, ref offset, out string address))
        {
            return false;
        }

        if (!TryReadPaddedString(packet, ref offset, out string typeTags) || !typeTags.StartsWith(','))
        {
            return false;
        }

        if (typeTags.Length < 2)
        {
            message = new OscMessage(address, null, null, null);
            return true;
        }

        char tag = typeTags[1];
        switch (tag)
        {
            case 'T':
                message = new OscMessage(address, true, 1, 1f);
                return true;

            case 'F':
                message = new OscMessage(address, false, 0, 0f);
                return true;

            case 'i':
                if (offset + 4 > packet.Length)
                {
                    return false;
                }

                int intVal = BinaryPrimitives.ReadInt32BigEndian(packet.Slice(offset, 4));
                message = new OscMessage(address, intVal != 0, intVal, intVal);
                return true;

            case 'f':
                if (offset + 4 > packet.Length)
                {
                    return false;
                }

                float floatVal = BinaryPrimitives.ReadSingleBigEndian(packet.Slice(offset, 4));
                message = new OscMessage(address, MathF.Abs(floatVal) > 0.5f, (int)MathF.Round(floatVal), floatVal);
                return true;

            default:
                message = new OscMessage(address, null, null, null);
                return true;
        }
    }

    private static void WritePaddedString(Stream stream, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
        stream.WriteByte(0);
        int remainder = (bytes.Length + 1) % 4;
        if (remainder != 0)
        {
            int pad = 4 - remainder;
            for (int i = 0; i < pad; i++)
            {
                stream.WriteByte(0);
            }
        }
    }

    private static bool TryReadPaddedString(ReadOnlySpan<byte> data, ref int offset, out string result)
    {
        result = string.Empty;
        if (offset >= data.Length)
        {
            return false;
        }

        int nullIdx = data[offset..].IndexOf((byte)0);
        if (nullIdx < 0)
        {
            return false;
        }

        result = Encoding.UTF8.GetString(data.Slice(offset, nullIdx));
        int consumed = nullIdx + 1;
        int padded = (consumed + 3) & ~3;
        offset += padded;
        return offset <= data.Length;
    }
}
