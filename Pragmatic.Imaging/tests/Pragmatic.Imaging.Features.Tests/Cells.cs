using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>The two shapes most cells share: a decode of a reference file, and an encode read back by the reference.</summary>
public static class Cells
{
    /// <summary>
    ///     Another library writes <paramref name="source" /> as <paramref name="format" />; the library under test decodes
    ///     it, and its pixels are the source's, exactly for a lossless kind and within <see cref="Expect.LossySsim" />
    ///     otherwise.
    /// </summary>
    public static void Decodes(string library, Format format, RgbaImage source, bool exact, Func<byte[], RgbaImage> decode)
    {
        var file = Reference.Encode(source, format, library);
        var decoded = decode(file);
        Compare(decoded, source, exact, $"{library} decoding {format}");
    }

    /// <summary>
    ///     The library under test writes <paramref name="source" />; another library reads the file, and its pixels are the
    ///     source's, exactly for a lossless kind and within <see cref="Expect.LossySsim" /> otherwise.
    /// </summary>
    public static void Encodes(string library, string what, RgbaImage source, bool exact, Func<RgbaImage, byte[]> encode)
    {
        var file = encode(source);
        var decoded = Reference.Decode(file, library);
        Compare(decoded, source, exact, $"{library} encoding {what}");
    }

    private static void Compare(RgbaImage actual, RgbaImage expected, bool exact, string what)
    {
        if (exact)
            Expect.Same(actual, expected, what);
        else
            Expect.Close(actual, expected, Expect.LossySsim, what);
    }
}
