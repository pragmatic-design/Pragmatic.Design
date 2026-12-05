namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     The tags of a TIFF's first directory that locate and describe its image rather than tell about it: the size, the
///     samples and their layout, the compression and its tables, where the strips or tiles are, the colour model, the
///     physical size and the page. A metadata writer copies them as they are, and an edit may not change them; every other
///     tag of the directory is metadata. The orientation is metadata here, as it is in the EXIF of every other container:
///     a strip keeps it only when told to.
/// </summary>
internal static class TiffImageTags
{
    public const ushort StripOffsets = 273, StripByteCounts = 279, TileOffsets = 324, TileByteCounts = 325;
    public const ushort SubIfds = 330, JpegInterchangeFormat = 513, JpegInterchangeFormatLength = 514;

    // TIFF 6.0, its baseline and extensions (sections 8 and 13 to 23), and the SGI tags libtiff reads.
    private static readonly HashSet<ushort> Tags =
    [
        254, 255, 256, 257, 258, 259, 262, 263, 264, 265, 266, 273, 277, 278, 279, 280, 281, 282, 283, 284, 286, 287, 288,
        289, 290, 291, 292, 293, 296, 297, 301, 317, 318, 319, 320, 321, 322, 323, 324, 325, 330, 332, 333, 334, 336, 337,
        338, 339, 340, 341, 342, 343, 344, 345, 346, 347, 351, 512, 513, 514, 515, 517, 518, 519, 520, 521, 529, 530, 531,
        532, 32995, 32996, 32997, 32998,
    ];

    public static bool Contains(ushort tag) => Tags.Contains(tag);
}
