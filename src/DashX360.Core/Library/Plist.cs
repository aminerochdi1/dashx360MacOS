using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DashX360.Core.Library;

/// <summary>
/// Reads the scalar values at the top level of a property list, in XML or binary form.
/// Nested arrays and dictionaries are skipped: an app's Info.plist only needs its top-level keys here.
/// </summary>
public static class Plist
{
    public static Dictionary<string, object> ReadTopLevel(byte[] data)
    {
        try
        {
            return data.AsSpan().StartsWith("bplist00"u8) ? ReadBinary(data) : ReadXml(data);
        }
        catch (Exception e) when (e is XmlException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            throw new FormatException("The property list is damaged.", e);
        }
    }

    private static Dictionary<string, object> ReadXml(byte[] data)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(data), settings);
        var dict = XDocument.Load(reader).Root?.Element("dict") ?? throw new FormatException("The property list has no dictionary.");
        var result = new Dictionary<string, object>();
        foreach (var key in dict.Elements("key"))
        {
            if (key.ElementsAfterSelf().FirstOrDefault() is not { } value) continue;
            switch (value.Name.LocalName)
            {
                case "string": result[key.Value] = value.Value; break;
                case "true": result[key.Value] = true; break;
                case "false": result[key.Value] = false; break;
                case "integer": result[key.Value] = long.Parse(value.Value, CultureInfo.InvariantCulture); break;
            }
        }
        return result;
    }

    private static Dictionary<string, object> ReadBinary(byte[] data)
    {
        var trailer = data.AsSpan(data.Length - 32);
        int offsetSize = trailer[6], refSize = trailer[7];
        var count = checked((int)BinaryPrimitives.ReadUInt64BigEndian(trailer[8..]));
        var root = checked((int)BinaryPrimitives.ReadUInt64BigEndian(trailer[16..]));
        var table = checked((int)BinaryPrimitives.ReadUInt64BigEndian(trailer[24..]));

        int OffsetOf(int index) => index >= 0 && index < count
            ? checked((int)ReadUInt(data, table + index * offsetSize, offsetSize))
            : throw new FormatException("The property list has a bad reference.");

        var position = OffsetOf(root);
        if (data[position] >> 4 != 0xD) throw new FormatException("The property list has no dictionary.");
        var pairs = ReadCount(data, ref position);
        var result = new Dictionary<string, object>();
        for (var i = 0; i < pairs; i++)
        {
            var key = ReadScalar(data, OffsetOf((int)ReadUInt(data, position + i * refSize, refSize)));
            var value = ReadScalar(data, OffsetOf((int)ReadUInt(data, position + (pairs + i) * refSize, refSize)));
            if (key is string name && value is not null) result[name] = value;
        }
        return result;
    }

    private static object? ReadScalar(byte[] data, int position)
    {
        var marker = data[position];
        switch (marker >> 4)
        {
            case 0x0: return marker switch { 0x08 => false, 0x09 => true, _ => null };
            case 0x1:
                var size = 1 << (marker & 0xF);
                return size <= 8 ? unchecked((long)ReadUInt(data, position + 1, size)) : null;
            case 0x5:
                var ascii = ReadCount(data, ref position);
                return Encoding.ASCII.GetString(data, position, ascii);
            case 0x6:
                var units = ReadCount(data, ref position);
                return Encoding.BigEndianUnicode.GetString(data, position, checked(units * 2));
            default: return null;
        }
    }

    /// <summary>Reads an object's length and moves position to its first content byte.</summary>
    private static int ReadCount(byte[] data, ref int position)
    {
        var count = data[position++] & 0xF;
        if (count != 0xF) return count;
        var size = 1 << (data[position++] & 0xF);
        count = checked((int)ReadUInt(data, position, size));
        position += size;
        return count;
    }

    private static ulong ReadUInt(byte[] data, int position, int size)
    {
        ulong value = 0;
        for (var i = 0; i < size; i++) value = value << 8 | data[position + i];
        return value;
    }
}
