namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     How an overlay's colour mixes with the colour beneath it, before alpha decides how much of the mix shows: the separable
///     blend modes of the W3C Compositing and Blending specification, with source-over compositing.
/// </summary>
public enum BlendMode
{
    /// <summary>The overlay's colour: plain source-over.</summary>
    Normal = 0,

    /// <summary>The product of the two: never lighter than either; white leaves the image as it is.</summary>
    Multiply = 1,

    /// <summary>The inverse of the product of the inverses: never darker than either; black leaves the image as it is.</summary>
    Screen = 2,

    /// <summary>Multiply where the image beneath is dark, screen where it is light: contrast rises, the image's tones stay.</summary>
    Overlay = 3,

    /// <summary>The darker of the two, channel by channel.</summary>
    Darken = 4,

    /// <summary>The lighter of the two, channel by channel.</summary>
    Lighten = 5,
}
