using Pragmatic.Imaging.Codecs.Analysis;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>How many pixels hold each 8-bit value of red, green, blue, alpha and luma (ITU-R 601-2, as Pillow's <c>L</c>).</summary>
    public ImageHistogram Histogram()
    {
        ThrowIfDisposed();
        return ImageHistogram.Of(_image);
    }

    /// <summary>
    /// At most <paramref name="count"/> colours the image is made of, each with the share of its visible pixels, the largest
    /// first: the same quantizer the GIF and PNG8 encoders use.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count"/> is outside 1..255.</exception>
    public IReadOnlyList<DominantColour> DominantColours(int count = 5)
    {
        ThrowIfDisposed();
        return Codecs.Analysis.DominantColours.Of(_image, count);
    }

    /// <summary>
    /// The image's perceptual hash (pHash, ImageHash's), 64 bits that stay close through resizing, recompression and
    /// retouching. Compare two with <see cref="Codecs.Analysis.PerceptualHash.Distance"/>: within 16 bits is a near-duplicate.
    /// </summary>
    public ulong PerceptualHash()
    {
        ThrowIfDisposed();
        return Codecs.Analysis.PerceptualHash.Dct(_image);
    }

    /// <summary>The image's difference hash (dHash, ImageHash's): cheaper than the perceptual hash, less robust to retouching.</summary>
    public ulong DifferenceHash()
    {
        ThrowIfDisposed();
        return Codecs.Analysis.PerceptualHash.Difference(_image);
    }
}
