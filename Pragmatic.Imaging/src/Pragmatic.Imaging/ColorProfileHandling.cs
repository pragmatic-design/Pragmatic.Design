namespace Pragmatic.Imaging;

/// <summary>What a load does with the ICC profile a JPEG or PNG carries.</summary>
public enum ColorProfileHandling
{
    /// <summary>
    ///     The pixels are converted to sRGB and the profile is dropped: what every operation and encoder assumes, and what a
    ///     browser shows for an untagged file.
    /// </summary>
    ConvertToSrgb,

    /// <summary>
    ///     The pixels stay as stored and the profile stays with them: it is written back when the image is saved as JPEG or
    ///     PNG, and a format that cannot carry it gets the pixels converted to sRGB at the encode. Only an RGB profile is
    ///     kept; any other reads as it does with <see cref="ConvertToSrgb" />.
    /// </summary>
    Keep,
}
