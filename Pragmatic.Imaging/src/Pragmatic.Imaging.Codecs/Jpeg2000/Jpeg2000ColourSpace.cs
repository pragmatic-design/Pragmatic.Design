namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The colour space a JP2 file declares for its components (ISO/IEC 15444-1 I.5.3.3), or <see cref="Unspecified" /> for
///     a bare codestream, whose components say nothing of their colour.
/// </summary>
internal enum Jpeg2000ColourSpace
{
    Unspecified,

    /// <summary>One grey component (enumerated 17).</summary>
    Greyscale,

    /// <summary>Red, green and blue (enumerated 16).</summary>
    Srgb,

    /// <summary>Luma and two colour differences, as sYCC defines them (enumerated 18).</summary>
    Sycc,

    /// <summary>Cyan, magenta, yellow and black (enumerated 12).</summary>
    Cmyk,

    /// <summary>The components of an ICC profile the file holds (method 2 or 3).</summary>
    IccProfile,

    /// <summary>An enumerated colour space other than the four above, named by <see cref="Jpeg2000Image.EnumeratedColourSpace" />.</summary>
    Other,
}
