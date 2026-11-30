namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     What a selective strip keeps of an image's metadata; everything else goes. What the pixels need to decode and show
///     right is never metadata here, and always stays: a JPEG's JFIF and Adobe segments, a PNG's transparency, gamma,
///     chromaticities, sRGB intent, physical size and animation.
/// </summary>
[Flags]
public enum KeptMetadata
{
    /// <summary>Nothing: no EXIF, XMP, colour profile, comment or IPTC.</summary>
    None = 0,

    /// <summary>The EXIF Orientation, alone in a new EXIF block, so a photo still shows upright. An orientation of 1 is the default and is not written.</summary>
    Orientation = 1,

    /// <summary>The EXIF Copyright and Artist, in the new EXIF block.</summary>
    Copyright = 2,

    /// <summary>The ICC colour profile: a JPEG's APP2 <c>ICC_PROFILE</c>, a PNG's iCCP.</summary>
    ColourProfile = 4,

    /// <summary>Comments: a JPEG's COM segments, a PNG's text chunks other than XMP.</summary>
    Comments = 8,

    /// <summary>IPTC-IIM: a JPEG's APP13 (Photoshop) segment.</summary>
    Iptc = 16,
}
