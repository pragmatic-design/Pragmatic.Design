namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>Bounds on the metadata blocks read from a file, against hostile files.</summary>
public sealed record MetadataLimits
{
    /// <summary>
    ///     The largest EXIF block read from a JPEG, PNG or WebP. A JPEG's APP1 segment holds at most 64 KB; a PNG or WebP
    ///     chunk has no such bound. A TIFF's EXIF is the file itself and is not held to this. Default: 1 MiB.
    /// </summary>
    public int MaximumExifBytes { get; init; } = 1024 * 1024;

    /// <summary>The most EXIF directories read, the image's chain and the Exif, GPS and interoperability ones. Default: 16.</summary>
    public int MaximumDirectories { get; init; } = 16;

    /// <summary>The most entries an EXIF directory may list. Default: 1024; a camera's IFD lists a few dozen.</summary>
    public int MaximumEntriesPerDirectory { get; init; } = 1024;

    /// <summary>
    ///     The largest XMP packet read, the main and the extended one each, in bytes. A phone's extended XMP carries its
    ///     depth map and gain map, a few megabytes. Default: 16 MiB.
    /// </summary>
    public int MaximumXmpBytes { get; init; } = 16 * 1024 * 1024;

    /// <summary>How deep XMP structures and arrays may nest. Default: 32; real packets go a few levels down.</summary>
    public int MaximumXmpDepth { get; init; } = 32;

    /// <summary>
    ///     The largest IPTC-IIM block read, and the Photoshop resources a JPEG carries it in, in bytes. A block may carry a
    ///     preview image (2:202). Default: 4 MiB.
    /// </summary>
    public int MaximumIptcBytes { get; init; } = 4 * 1024 * 1024;

    /// <summary>The most IPTC datasets read. Default: 4096; an agency's block lists a few dozen, keywords included.</summary>
    public int MaximumIptcDataSets { get; init; } = 4096;

    public static MetadataLimits Default { get; } = new();
}
