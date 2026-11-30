namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>Bounds on an EXIF block, against hostile files.</summary>
public sealed record ExifLimits
{
    /// <summary>
    ///     The largest EXIF block read from a JPEG, PNG or WebP. A JPEG's APP1 segment holds at most 64 KB; a PNG or WebP
    ///     chunk has no such bound. A TIFF's EXIF is the file itself and is not held to this. Default: 1 MiB.
    /// </summary>
    public int MaximumBlockBytes { get; init; } = 1024 * 1024;

    /// <summary>The most directories read, the image's chain and the Exif, GPS and interoperability ones. Default: 16.</summary>
    public int MaximumDirectories { get; init; } = 16;

    /// <summary>The most entries a directory may list. Default: 1024; a camera's IFD lists a few dozen.</summary>
    public int MaximumEntriesPerDirectory { get; init; } = 1024;

    public static ExifLimits Default { get; } = new();
}
