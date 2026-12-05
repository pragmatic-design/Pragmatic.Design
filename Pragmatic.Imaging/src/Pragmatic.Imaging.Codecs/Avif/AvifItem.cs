namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     An item of the file's <c>meta</c> box (ISO/IEC 23008-12, HEIF): an image, an auxiliary image such as an alpha
///     plane, or metadata such as an <c>Exif</c> block or an XMP packet (<c>mime</c>, <c>application/rdf+xml</c>).
/// </summary>
/// <param name="Id">The item ID.</param>
/// <param name="Type">The item type, its four characters (<c>av01</c>, <c>grid</c>, <c>Exif</c>, <c>mime</c>).</param>
/// <param name="ContentType">A <c>mime</c> item's content type; empty for any other.</param>
/// <param name="Extents">Where its data is, in order: file offsets and lengths, those in an <c>idat</c> box included.</param>
internal sealed record AvifItem(uint Id, string Type, string ContentType, (int Offset, int Length)[] Extents)
{
    /// <summary>The data's length, every extent together.</summary>
    public int Length => Extents.Sum(e => e.Length);

    /// <summary>The data in one piece: the extent itself when there is one, a copy of them joined when there are more.</summary>
    public ReadOnlySpan<byte> Data(ReadOnlySpan<byte> file)
    {
        if (Extents.Length == 1)
            return file.Slice(Extents[0].Offset, Extents[0].Length);
        var joined = new byte[Length];
        var at = 0;
        foreach (var (offset, length) in Extents)
        {
            file.Slice(offset, length).CopyTo(joined.AsSpan(at));
            at += length;
        }

        return joined;
    }
}
