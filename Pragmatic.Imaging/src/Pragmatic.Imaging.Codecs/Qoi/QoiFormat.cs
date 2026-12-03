namespace Pragmatic.Imaging.Codecs.Qoi;

/// <summary>The constants of the QOI specification that the decoder and the encoder share.</summary>
internal static class QoiFormat
{
    public const int HeaderSize = 14;
    public const byte OpRgb = 0xFE;
    public const byte OpRgba = 0xFF;
    public const byte OpIndex = 0x00;
    public const byte OpDiff = 0x40;
    public const byte OpLuma = 0x80;
    public const byte OpRun = 0xC0;

    /// <summary>Seven zero bytes and a one, after the last pixel.</summary>
    public static ReadOnlySpan<byte> EndMarker => [0, 0, 0, 0, 0, 0, 0, 1];

    /// <summary>The slot of the running index a pixel goes to.</summary>
    public static int Hash(byte r, byte g, byte b, byte a) => (r * 3 + g * 5 + b * 7 + a * 11) % 64;
}
