namespace Pragmatic.Imaging.Codecs;

/// <summary>An 8-bit colour with straight alpha: a background, a padding, a fill. Deeper formats take it scaled to their range.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>Fully transparent black.</summary>
    public static Rgba Transparent => new(0, 0, 0, 0);

    /// <summary>Opaque white.</summary>
    public static Rgba White => new(255, 255, 255);

    /// <summary>Opaque black.</summary>
    public static Rgba Black => new(0, 0, 0);
}
