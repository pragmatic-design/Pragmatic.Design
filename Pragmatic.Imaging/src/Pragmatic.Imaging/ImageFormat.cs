namespace Pragmatic.Imaging;

/// <summary>
/// Supported image formats.
/// </summary>
public enum ImageFormat
{
    /// <summary>Format could not be determined from the image header.</summary>
    Unknown = 0,

    /// <summary>Portable Network Graphics — lossless, supports transparency.</summary>
    Png = 1,

    /// <summary>JPEG — lossy compression, no transparency. Quality 1–100.</summary>
    Jpeg = 2,

    /// <summary>WebP — modern format with both lossy and lossless modes.</summary>
    WebP = 3,

    /// <summary>AVIF — AV1-based image format; high compression, HDR support.</summary>
    Avif = 4,

    /// <summary>GIF — indexed-color, supports animation (encode writes first frame only).</summary>
    Gif = 5,

    /// <summary>BMP — uncompressed Windows bitmap.</summary>
    Bmp = 6,

    /// <summary>TIFF — flexible multi-page format; lossless.</summary>
    Tiff = 7,

    /// <summary>ICO — a Windows icon; a CUR cursor reads as one. Encode writes one entry of at most 256 x 256.</summary>
    Ico = 8,

    /// <summary>TGA — Truevision Targa; encode writes run-length true colour.</summary>
    Tga = 9,

    /// <summary>PBM, PGM and PPM — the Netpbm formats; encode writes binary PGM for grey images and PPM otherwise, without alpha.</summary>
    Pnm = 10,

    /// <summary>QOI — the Quite OK Image format; lossless.</summary>
    Qoi = 11,

    /// <summary>
    ///     SVG — a vector drawing, rendered at the size it asks for; decode only. The static subset is drawn, and nothing
    ///     outside the file is fetched.
    /// </summary>
    Svg = 12,

    /// <summary>
    ///     JPEG 2000 — a JP2 file or a bare J2K codestream (ITU-T T.800); decode only. Every progression order, tiles,
    ///     precincts, regions of interest, both wavelets; a JP2 file's palette, opacity and colour space are applied.
    /// </summary>
    Jpeg2000 = 13
}
