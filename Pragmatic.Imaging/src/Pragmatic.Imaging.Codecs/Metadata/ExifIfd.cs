namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>The directory (IFD) of an EXIF block a tag was read from.</summary>
public enum ExifIfd
{
    /// <summary>IFD0: the image's own tags (camera, software, dates, copyright, orientation).</summary>
    Image,

    /// <summary>IFD1: the embedded thumbnail's tags.</summary>
    Thumbnail,

    /// <summary>The Exif IFD: how the picture was taken (exposure, lens, date taken).</summary>
    Exif,

    /// <summary>The GPS IFD: where it was taken.</summary>
    Gps,

    /// <summary>The interoperability IFD.</summary>
    Interoperability,
}
