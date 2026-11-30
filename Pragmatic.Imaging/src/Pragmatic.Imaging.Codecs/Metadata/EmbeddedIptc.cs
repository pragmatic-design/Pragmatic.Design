using System.Buffers.Binary;
using System.Text;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Where a container keeps its IPTC-IIM block:
///     <list type="bullet">
///         <item>a JPEG's APP13 segments ("Photoshop 3.0"), whose image resources hold it as resource 0x0404;</item>
///         <item>a PNG's text chunk "Raw profile type iptc", hexadecimal, as ImageMagick and ExifTool write it;</item>
///         <item>a TIFF's tag 33723, else its Photoshop resources in tag 34377.</item>
///     </list>
/// </summary>
internal static class EmbeddedIptc
{
    private const byte App13 = 0xED;
    private const ushort IptcResource = 0x0404;
    private const ushort TiffIptcTag = 0x83BB;
    private const ushort TiffPhotoshopTag = 0x8649;
    private const uint Text = 0x74455874, CompressedText = 0x7A545874, InternationalText = 0x69545874;

    private static ReadOnlySpan<byte> PhotoshopHeader => "Photoshop 3.0\0"u8;

    private static ReadOnlySpan<byte> PngKeyword => "Raw profile type iptc\0"u8;

    /// <summary>The block's bytes, or null when the file carries none.</summary>
    public static byte[]? Find(ReadOnlySpan<byte> file, MetadataLimits limits)
    {
        if (file.Length >= 3 && file[0] == 0xFF && file[1] == 0xD8 && file[2] == 0xFF)
            return Jpeg(file, limits);
        if (file.Length >= PngChunks.SignatureLength && file[0] == 0x89 && file[1..].StartsWith("PNG"u8))
            return Png(file, limits);
        if (file.Length >= 8 && (file.StartsWith("II*\0"u8) || file.StartsWith("MM\0*"u8)))
            return Tiff(file, limits);
        return null;
    }

    /// <summary>
    ///     The IPTC resource among Photoshop image resources: each a signature ("8BIM"), a number, a Pascal name padded to
    ///     an even length, a size, and that many bytes padded to an even length. Null when there is none; a resource running
    ///     past the end is damaged and ends the search.
    /// </summary>
    public static byte[]? FromPhotoshop(ReadOnlySpan<byte> resources)
    {
        var at = 0;
        while (at + 12 <= resources.Length && resources.Slice(at, 4).SequenceEqual("8BIM"u8))
        {
            var id = BinaryPrimitives.ReadUInt16BigEndian(resources[(at + 4)..]);
            var nameLength = resources[at + 6];
            var sizeAt = at + 6 + ((nameLength + 2) & ~1);
            if (sizeAt + 4 > resources.Length)
                return null;
            var size = BinaryPrimitives.ReadUInt32BigEndian(resources[sizeAt..]);
            var dataAt = sizeAt + 4;
            if (size > (uint)(resources.Length - dataAt))
                return null;
            if (id == IptcResource)
                return resources.Slice(dataAt, (int)size).ToArray();
            at = dataAt + (int)size + (int)(size & 1);
        }

        return null;
    }

    private static byte[]? Jpeg(ReadOnlySpan<byte> jpeg, MetadataLimits limits) =>
        JpegResources(jpeg, limits) is { } resources ? FromPhotoshop(resources) : null;

    /// <summary>A JPEG's Photoshop resources: the APP13 segments' contents after their header, which are one stream.</summary>
    public static byte[]? JpegResources(ReadOnlySpan<byte> jpeg, MetadataLimits limits)
    {
        using var resources = new MemoryStream();
        foreach (var segment in JpegSegments.Read(jpeg, out _, prefixOnly: true))
        {
            var data = jpeg.Slice(segment.DataOffset, segment.DataLength);
            if (segment.Marker != App13 || !data.StartsWith(PhotoshopHeader))
                continue;
            if (resources.Length + data.Length > limits.MaximumIptcBytes)
                throw new MetadataException($"The Photoshop resources are over {limits.MaximumIptcBytes} bytes.", MetadataError.TooLarge);
            resources.Write(data[PhotoshopHeader.Length..]);
        }

        return resources.Length == 0 ? null : resources.ToArray();
    }

    private static byte[]? Png(ReadOnlySpan<byte> png, MetadataLimits limits) =>
        PngProfile(png, limits) is not { } profile ? null : profile.AsSpan().StartsWith("8BIM"u8) ? FromPhotoshop(profile) : profile;

    /// <summary>A PNG's IPTC profile as decoded from its text: Photoshop resources, or the datasets alone.</summary>
    public static byte[]? PngProfile(ReadOnlySpan<byte> png, MetadataLimits limits)
    {
        foreach (var chunk in PngChunks.Read(png))
        {
            var data = png.Slice(chunk.DataOffset, chunk.DataLength);
            if (chunk.Type is not (Text or CompressedText or InternationalText) || !data.StartsWith(PngKeyword))
                continue;
            var rest = data[PngKeyword.Length..];
            var text = chunk.Type switch
            {
                CompressedText when rest.Length > 0 => MetadataInflater.Inflate(rest[1..], limits.MaximumIptcBytes * 2 + 64, "IPTC profile"),
                InternationalText => InternationalTextOf(rest, limits),
                _ => rest.ToArray(),
            };
            return text is null ? null : RawProfile(text, limits);
        }

        return null;
    }

    /// <summary>Whether a PNG chunk is the IPTC profile's text.</summary>
    public static bool IsPngProfile(ReadOnlySpan<byte> png, PngChunk chunk) =>
        chunk.Type is Text or CompressedText or InternationalText && png.Slice(chunk.DataOffset, chunk.DataLength).StartsWith(PngKeyword);

    // iTXt after the keyword: compression flag, method, language\0, translated keyword\0, text.
    private static byte[]? InternationalTextOf(ReadOnlySpan<byte> rest, MetadataLimits limits)
    {
        if (rest.Length < 2)
            return null;
        var compressed = rest[0] == 1;
        rest = rest[2..];
        for (var skip = 0; skip < 2; skip++)
        {
            var nul = rest.IndexOf((byte)0);
            if (nul < 0)
                return null;
            rest = rest[(nul + 1)..];
        }

        return compressed ? MetadataInflater.Inflate(rest, limits.MaximumIptcBytes * 2 + 64, "IPTC profile") : rest.ToArray();
    }

    // "\n<name>\n<spaces><length>\n<hexadecimal, in lines>": the profile's bytes, or null when it is not that form.
    private static byte[]? RawProfile(byte[] text, MetadataLimits limits)
    {
        var lines = Encoding.ASCII.GetString(text).Split('\n', 4);
        if (lines.Length < 4 || !int.TryParse(lines[2].Trim(), out var length) || length < 0)
            return null;
        if (length > limits.MaximumIptcBytes)
            throw new MetadataException($"The IPTC profile declares {length} bytes; the limit is {limits.MaximumIptcBytes}.", MetadataError.TooLarge);
        var profile = new byte[length];
        var hex = lines[3];
        var count = 0;
        for (var i = 0; i + 1 < hex.Length && count < length;)
        {
            if (char.IsWhiteSpace(hex[i]))
            {
                i++;
                continue;
            }

            if (!byte.TryParse(hex.AsSpan(i, 2), System.Globalization.NumberStyles.HexNumber, null, out profile[count]))
                return null;
            count++;
            i += 2;
        }

        return count == length ? profile : null;
    }

    private static byte[]? Tiff(ReadOnlySpan<byte> tiff, MetadataLimits limits)
    {
        var exif = ExifReader.FromImage(tiff, limits);
        if (exif?.Find(ExifIfd.Image, TiffIptcTag) is { } iptc)
            return iptc.Value.ToArray();
        return exif?.Find(ExifIfd.Image, TiffPhotoshopTag) is { } photoshop ? FromPhotoshop(photoshop.Value) : null;
    }
}
