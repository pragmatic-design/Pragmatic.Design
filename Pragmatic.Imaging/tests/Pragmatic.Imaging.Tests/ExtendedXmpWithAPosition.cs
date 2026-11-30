using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Google.jpg with a position added to its extended XMP packet: no tool at hand writes one there, so the bytes are put
///     together here, by hand and without the writer under test. The extension is reassembled from its segments, the
///     attribute inserted, its GUID (the MD5 of the packet) recomputed and written into the main packet, and the extension
///     split again into segments of the size Google's camera used.
/// </summary>
internal static class ExtendedXmpWithAPosition
{
    public const string Latitude = "45,27.852N";

    private static ReadOnlySpan<byte> MainHeader => "http://ns.adobe.com/xap/1.0/\0"u8;

    private static ReadOnlySpan<byte> ExtendedHeader => "http://ns.adobe.com/xmp/extension/\0"u8;

    public static byte[] Build()
    {
        var jpeg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Xmp", "Google.jpg"));
        var segments = new List<(int At, int Length)>();
        var scan = 2;
        while (jpeg[scan + 1] != 0xDA)
        {
            var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(scan + 2));
            segments.Add((scan, length));
            scan += length;
        }

        byte[]? extension = null;
        string? oldGuid = null;
        var partSize = 0;
        foreach (var (at, length) in segments)
        {
            if (!IsApp1(jpeg, at, ExtendedHeader))
                continue;
            var part = jpeg.AsSpan(at + 4 + ExtendedHeader.Length, length - 4 - ExtendedHeader.Length);
            oldGuid = Encoding.ASCII.GetString(part[..32]);
            extension ??= new byte[BinaryPrimitives.ReadUInt32BigEndian(part[32..])];
            part[40..].CopyTo(extension.AsSpan((int)BinaryPrimitives.ReadUInt32BigEndian(part[36..])));
            partSize = Math.Max(partSize, part.Length - 40);
        }

        var text = Encoding.UTF8.GetString(extension!);
        var description = text.IndexOf("<rdf:Description ", StringComparison.Ordinal);
        if (description < 0)
            throw new InvalidOperationException("Google.jpg's extended packet has no rdf:Description to add the position to.");
        text = text.Insert(description + "<rdf:Description ".Length,
            $"xmlns:exif=\"http://ns.adobe.com/exif/1.0/\" exif:GPSLatitude=\"{Latitude}\" ");
        var packet = Encoding.UTF8.GetBytes(text);
        var guid = Convert.ToHexString(MD5.HashData(packet));

        var output = new List<byte>(jpeg[..2]);
        var extensionWritten = false;
        foreach (var (at, length) in segments)
        {
            var segment = jpeg.AsSpan(at, length);
            if (IsApp1(jpeg, at, ExtendedHeader))
            {
                if (!extensionWritten)
                    WriteExtension(output, packet, guid, partSize);
                extensionWritten = true;
            }
            else if (IsApp1(jpeg, at, MainHeader))
            {
                // The GUID is 32 ASCII digits either way, so the segment keeps its length.
                var main = Encoding.Latin1.GetString(segment).Replace(oldGuid!, guid, StringComparison.Ordinal);
                output.AddRange(Encoding.Latin1.GetBytes(main));
            }
            else
            {
                output.AddRange(segment);
            }
        }

        output.AddRange(jpeg.AsSpan(scan));
        return [.. output];
    }

    private static bool IsApp1(byte[] jpeg, int at, ReadOnlySpan<byte> header) => jpeg[at + 1] == 0xE1 && jpeg.AsSpan(at + 4).StartsWith(header);

    private static void WriteExtension(List<byte> output, byte[] packet, string guid, int partSize)
    {
        for (var offset = 0; offset < packet.Length; offset += partSize)
        {
            var part = packet.AsSpan(offset, Math.Min(partSize, packet.Length - offset));
            var data = new List<byte>();
            data.AddRange(ExtendedHeader);
            data.AddRange(Encoding.ASCII.GetBytes(guid));
            var numbers = new byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(numbers, (uint)packet.Length);
            BinaryPrimitives.WriteUInt32BigEndian(numbers.AsSpan(4), (uint)offset);
            data.AddRange(numbers);
            data.AddRange(part);
            output.AddRange([0xFF, 0xE1, (byte)((data.Count + 2) >> 8), (byte)(data.Count + 2)]);
            output.AddRange(data);
        }
    }
}
