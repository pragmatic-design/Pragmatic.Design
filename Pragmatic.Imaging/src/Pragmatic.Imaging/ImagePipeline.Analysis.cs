using Pragmatic.Imaging.Codecs.Analysis;
using Pragmatic.Imaging.Codecs.Transforms;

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

    /// <summary>
    /// The image's BlurHash, <paramref name="componentsX"/> × <paramref name="componentsY"/> components (1 to 9 each), for a
    /// blurred placeholder. Computed on a copy made to fit 100 × 100 (Lanczos), as a placeholder needs no more detail; the
    /// image is left as it is.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a component count is outside 1..9.</exception>
    public string BlurHash(int componentsX = 4, int componentsY = 3)
    {
        ThrowIfDisposed();
        using var reduced = ReducedForPlaceholder();
        return Codecs.Analysis.BlurHash.Encode(reduced ?? _image, componentsX, componentsY);
    }

    /// <summary>
    /// The image's ThumbHash, about 25 bytes that keep its colours, its aspect ratio and its transparency. Computed on a copy
    /// made to fit 100 × 100 (Lanczos), the largest ThumbHash takes; the image is left as it is.
    /// </summary>
    public byte[] ThumbHash()
    {
        ThrowIfDisposed();
        using var reduced = ReducedForPlaceholder();
        return Codecs.Analysis.ThumbHash.Encode(reduced ?? _image);
    }

    /// <summary>A pipeline holding the <paramref name="width"/> × <paramref name="height"/> placeholder a BlurHash decodes to.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="hash"/> is not a BlurHash.</exception>
    public static ImagePipeline FromBlurHash(string hash, uint width = 32, uint height = 32) =>
        new(Codecs.Analysis.BlurHash.Decode(hash, Dimension(width), Dimension(height)));

    /// <summary>A pipeline holding the placeholder a ThumbHash decodes to, at most 32 pixels a side in the image's aspect ratio.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="hash"/> is too short to be a ThumbHash.</exception>
    public static ImagePipeline FromThumbHash(ReadOnlySpan<byte> hash) => new(Codecs.Analysis.ThumbHash.Decode(hash));

    private Codecs.PixelBuffer? ReducedForPlaceholder()
    {
        var side = Codecs.Analysis.ThumbHash.MaxSide;
        if (_image.Width <= side && _image.Height <= side)
            return null;
        var (width, height) = FitBox.Fit(_image.Width, _image.Height, side, side);
        return Resampler.Resize(_image, width, height);
    }
}
