namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>Why a metadata block was refused.</summary>
public enum MetadataError
{
    /// <summary>The block is larger than <see cref="MetadataLimits" /> allow.</summary>
    TooLarge,

    /// <summary>The block holds more directories, or a directory more entries, than the limits allow.</summary>
    TooManyEntries,

    /// <summary>A directory points back to one already read: a loop a reader would follow forever.</summary>
    Cyclic,

    /// <summary>XMP structures nest deeper than <see cref="MetadataLimits.MaximumXmpDepth" />.</summary>
    TooDeep,

    /// <summary>An XMP packet given to be read is not well-formed XML. Found in an image, such a packet is left out instead.</summary>
    Malformed,

    /// <summary>An XMP packet declares a DTD, which XMP never needs and an entity expansion or an external fetch does.</summary>
    Prohibited,
}
