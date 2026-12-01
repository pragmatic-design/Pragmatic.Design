namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>How <see cref="SmartCrop" /> decides what to keep.</summary>
public enum SmartCropStrategy
{
    /// <summary>
    ///     Centre the crop on the point that draws the eye: edges, skin tones and saturated colour, found on a 32-pixel copy.
    ///     libvips's default.
    /// </summary>
    Attention = 0,

    /// <summary>Trim the edge whose strip has less going on (lower histogram entropy), a slice at a time, until the crop fits.</summary>
    Entropy = 1,
}
