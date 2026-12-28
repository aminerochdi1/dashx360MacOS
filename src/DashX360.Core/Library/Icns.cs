using System.Buffers.Binary;

namespace DashX360.Core.Library;

/// <summary>Finds a PNG inside an Apple .icns file. Old icons without one return null.</summary>
public static class Icns
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G'];
    private const int PreferredWidth = 256;

    public static byte[]? FindPng(byte[] data)
    {
        if (!data.AsSpan().StartsWith("icns"u8)) return null;
        (int Offset, int Length, int Width) best = default;
        for (long offset = 8; offset + 8 <= data.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)offset + 4));
            if (length < 8 || offset + length > data.Length) break;
            var start = (int)offset + 8;
            var body = data.AsSpan(start, (int)length - 8);
            if (body.Length > 24 && body.StartsWith(PngSignature))
            {
                var width = BinaryPrimitives.ReadInt32BigEndian(body[16..]);
                // The smallest image that is large enough, otherwise the largest.
                if (best.Width < PreferredWidth ? width > best.Width : width >= PreferredWidth && width < best.Width)
                    best = (start, body.Length, width);
            }
            offset += length;
        }
        return best.Length == 0 ? null : data.AsSpan(best.Offset, best.Length).ToArray();
    }
}
