namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>
///     One library on the stages of <c>UploadPathBenchmarks</c>: the same inputs, the same targets, each through the
///     library's own fastest path for it (a decode that shrinks on load where the library has one). Every library runs
///     on one thread, as Pragmatic.Imaging does, and with no cache that could answer a repeated call without doing it.
/// </summary>
/// <remarks>
///     The raw-pixel stages start from an image the library already holds, built once from the fixture's RGBA on the
///     first call (which BenchmarkDotNet's warm-up takes): what is timed is the resize or the encode, not the import. A
///     library that never runs those stages never builds it, so the memory measure of the others holds no raw photo.
/// </remarks>
public interface IImagingLibrary : IDisposable
{
    string Name { get; }

    /// <summary>The library's version as its assembly states it, for the report.</summary>
    string Version { get; }

    /// <summary>Decodes the 4 MP JPEG to pixels; the width read back.</summary>
    int Decode(byte[] jpeg);

    /// <summary>Decodes the JPEG into the 400 × 300 box (400 × 267); the thumbnail's width.</summary>
    int DecodeThumbnail(byte[] jpeg);

    /// <summary>The thumbnail, encoded as a JPEG at quality 85.</summary>
    byte[] DecodeThumbnailEncodeJpeg(byte[] jpeg);

    /// <summary>Decodes the 2 MP PNG and encodes it again, at zlib level 1 or at the library's default level.</summary>
    byte[] PngRoundTrip(byte[] png, bool fastest);

    /// <summary>The thumbnail of the 4 MP photo the library holds as raw pixels; its width.</summary>
    int ThumbnailFromRgba();

    /// <summary>The 400 × 267 photo the library holds, encoded as a JPEG at quality 85.</summary>
    byte[] EncodeSmallJpeg();
}
