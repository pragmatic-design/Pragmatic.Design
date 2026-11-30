namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>Why a metadata block was refused.</summary>
public enum MetadataError
{
    /// <summary>The block is larger than <see cref="ExifLimits.MaximumBlockBytes" />.</summary>
    TooLarge,

    /// <summary>The block holds more directories, or a directory more entries, than the limits allow.</summary>
    TooManyEntries,

    /// <summary>A directory points back to one already read: a loop a reader would follow forever.</summary>
    Cyclic,
}
