using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>Apply a Gaussian blur with the specified sigma. Zero means the default of 0.8.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="sigma"/> is negative, NaN or infinite.</exception>
    public ImagePipeline Blur(float sigma)
    {
        ThrowIfDisposed();
        Replace(GaussianBlur.Blur(_image, sigma));
        return this;
    }

    /// <summary>
    /// Apply an unsharp mask: <paramref name="amount"/> times the difference from a Gaussian blur of
    /// <paramref name="sigma"/> added back, where that difference exceeds <paramref name="threshold"/> 8-bit steps.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="sigma"/> is not a positive, finite number, or <paramref name="amount"/> is negative or not finite.
    /// </exception>
    public ImagePipeline Sharpen(float sigma = 1.0f, int threshold = 1, float amount = 1.0f)
    {
        ThrowIfDisposed();
        Replace(GaussianBlur.Unsharpen(_image, sigma, threshold, amount));
        return this;
    }

    /// <summary>
    /// Convolve the colour with a kernel <paramref name="kernelWidth"/> wide, row by row, both sides odd, each weight applied
    /// to the pixel it lies over, plus <paramref name="bias"/> as a fraction of full scale; alpha is kept.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown for a kernel that is not an odd-sided rectangle of finite weights.</exception>
    public ImagePipeline Convolve(ReadOnlySpan<float> kernel, int kernelWidth, float bias = 0f)
    {
        ThrowIfDisposed();
        Replace(ImageFilters.Convolve(_image, kernel, kernelWidth, bias));
        return this;
    }

    /// <summary>Replace each channel by its median over the square of <paramref name="radius"/> around it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="radius"/> is less than one.</exception>
    public ImagePipeline Median(int radius = 1)
    {
        ThrowIfDisposed();
        Replace(ImageFilters.Median(_image, radius));
        return this;
    }

    /// <summary>Sobel's edges: the gradient magnitude of the luma, in grey; alpha is kept.</summary>
    public ImagePipeline Sobel()
    {
        ThrowIfDisposed();
        Replace(ImageFilters.Sobel(_image));
        return this;
    }
}
