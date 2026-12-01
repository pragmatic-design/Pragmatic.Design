using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Analysis;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Imaging.Native;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     Each pipeline operation on the 4 MP photo already decoded: the managed operation Pragmatic.Imaging
///     runs now against the Rust function it ran before, on the same pixels.
/// </summary>
/// <remarks>
///     The engines do not do the same work, and that is the point of measuring both. The native library
///     copies its input into a new buffer for every operation and the pipeline frees the old one; the
///     managed flips, greyscale, brightness and contrast change the pixels in place, and the rest write a
///     new buffer from the pool. Each row is what one call costs the pipeline with that engine.
/// </remarks>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public unsafe class OperationBenchmarks
{
    private const uint Width = Fixtures.JpegWidth;
    private const uint Height = Fixtures.JpegHeight;

    private PixelBuffer _image = null!;
    private PixelBuffer _overlay = null!;
    private PixelBuffer _mask = null!;
    private PixelBuffer _mark = null!;
    private PixelBuffer _placeholder = null!;
    private string _blurHash = null!;
    private byte[] _thumbHash = null!;

    [GlobalSetup]
    public void Setup()
    {
        _image = new PixelBuffer(Fixtures.JpegWidth, Fixtures.JpegHeight);
        Fixtures.Rgba4Mp.CopyTo(_image.Pixels);

        // Translucent overlays cut from the photo itself, an alpha ramp across each, so every pixel takes the blend.
        _overlay = Ramped(PixelGeometry.Crop(_image, 0, 0, (int)Width / 2, (int)Height / 2));
        _mask = Ramped(PixelGeometry.Crop(_image, 0, 0, (int)Width, (int)Height));
        _mark = Ramped(PixelGeometry.Crop(_image, 0, 0, 240, 80));
        var (placeholderWidth, placeholderHeight) = FitBox.Fit((int)Width, (int)Height, ThumbHash.MaxSide, ThumbHash.MaxSide);
        _placeholder = Resampler.Resize(_image, placeholderWidth, placeholderHeight);
        _blurHash = BlurHash.Encode(_placeholder);
        _thumbHash = ThumbHash.Encode(_placeholder);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _image.Dispose();
        _overlay.Dispose();
        _mask.Dispose();
        _mark.Dispose();
        _placeholder.Dispose();
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Rotate 90")]
    public void Rotate90_Native() => Free(Native((p, l, o, ol) =>
    {
        uint w, h;
        return NativeImports.pragmatic_image_rotate(p, l, Width, Height, 90, o, ol, &w, &h);
    }));

    [Benchmark, BenchmarkCategory("Rotate 90")]
    public void Rotate90_Managed() => PixelGeometry.Rotate90(_image).Dispose();

    [Benchmark(Baseline = true), BenchmarkCategory("Flip horizontal")]
    public void FlipHorizontal_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_flip(p, l, Width, Height, 1, o, ol)));

    [Benchmark, BenchmarkCategory("Flip horizontal")]
    public void FlipHorizontal_Managed() => PixelGeometry.FlipHorizontal(_image);

    [Benchmark(Baseline = true), BenchmarkCategory("Crop the centre quarter")]
    public void Crop_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_crop(p, l, Width, Height, Width / 4, Height / 4, Width / 2, Height / 2, o, ol)));

    [Benchmark, BenchmarkCategory("Crop the centre quarter")]
    public void Crop_Managed() => PixelGeometry.Crop(_image, (int)Width / 4, (int)Height / 4, (int)Width / 2, (int)Height / 2).Dispose();

    [Benchmark(Baseline = true), BenchmarkCategory("Grayscale")]
    public void Grayscale_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_grayscale(p, l, Width, Height, o, ol)));

    [Benchmark, BenchmarkCategory("Grayscale")]
    public void Grayscale_Managed() => PixelAdjustments.Grayscale(_image);

    [Benchmark(Baseline = true), BenchmarkCategory("Brightness +30")]
    public void Brightness_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_brightness(p, l, Width, Height, 30, o, ol)));

    [Benchmark, BenchmarkCategory("Brightness +30")]
    public void Brightness_Managed() => PixelAdjustments.Brightness(_image, 30);

    [Benchmark(Baseline = true), BenchmarkCategory("Contrast +20")]
    public void Contrast_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_contrast(p, l, Width, Height, 20f, o, ol)));

    [Benchmark, BenchmarkCategory("Contrast +20")]
    public void Contrast_Managed() => PixelAdjustments.Contrast(_image, 20f);

    [Benchmark(Baseline = true), BenchmarkCategory("Blur sigma 2")]
    public void Blur_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_blur(p, l, Width, Height, 2f, o, ol)));

    [Benchmark, BenchmarkCategory("Blur sigma 2")]
    public void Blur_Managed() => GaussianBlur.Blur(_image, 2f).Dispose();

    [Benchmark(Baseline = true), BenchmarkCategory("Sharpen sigma 1")]
    public void Sharpen_Native() => Free(Native((p, l, o, ol) => NativeImports.pragmatic_image_sharpen(p, l, Width, Height, 1f, 1, o, ol)));

    [Benchmark, BenchmarkCategory("Sharpen sigma 1")]
    public void Sharpen_Managed() => GaussianBlur.Unsharpen(_image, 1f, 1).Dispose();

    // The colour matrices the native library never had: managed alone, in place, so each row is its compute and nothing
    // else, and allocates nothing.

    [Benchmark, BenchmarkCategory("Saturate 1.5")]
    public void Saturate_Managed() => ColourMatrix.Saturate(_image, 1.5f);

    [Benchmark, BenchmarkCategory("Hue rotate 90")]
    public void HueRotate_Managed() => ColourMatrix.HueRotate(_image, 90f);

    [Benchmark, BenchmarkCategory("Sepia")]
    public void Sepia_Managed() => ColourMatrix.Sepia(_image, 1f);

    [Benchmark, BenchmarkCategory("Invert")]
    public void Invert_Managed() => ColourMatrix.Invert(_image);

    [Benchmark, BenchmarkCategory("Tint")]
    public void Tint_Managed() => ColourMatrix.Tint(_image, 230, 120, 40, 0.6f);

    // The point adjustments: a 256-entry table built per call, then applied in place.

    [Benchmark, BenchmarkCategory("Gamma 2.2")]
    public void Gamma_Managed() => PointAdjustments.Gamma(_image, 2.2f);

    [Benchmark, BenchmarkCategory("Levels")]
    public void Levels_Managed() => PointAdjustments.Levels(_image, 30, 220, 1.3f, 10, 240);

    [Benchmark, BenchmarkCategory("Curves, five points")]
    public void Curves_Managed() => PointAdjustments.Curves(_image, [(0, 0), (64, 40), (128, 128), (192, 215), (255, 255)]);

    [Benchmark, BenchmarkCategory("Threshold 128")]
    public void Threshold_Managed() => PointAdjustments.Threshold(_image, 128);

    // Geometry beyond right angles: each writes a new buffer, disposed at once.

    [Benchmark, BenchmarkCategory("Rotate 30, expanded")]
    public void RotateAny_Managed() => ImageGeometry.Rotate(_image, 30f, Rgba.White).Dispose();

    [Benchmark, BenchmarkCategory("Affine")]
    public void Affine_Managed() => ImageGeometry.Affine(_image, [0.8, 0.2, 10, -0.1, 0.9, 20], (int)Width, (int)Height, Rgba.Black).Dispose();

    [Benchmark, BenchmarkCategory("Perspective")]
    public void Perspective_Managed() =>
        ImageGeometry.Perspective(_image, [(30, 10), (Width - 21, 40), (Width - 51, Height - 11), (10, Height - 31)], Rgba.Black).Dispose();

    [Benchmark, BenchmarkCategory("Pad 32 each side")]
    public void Pad_Managed() => ImageGeometry.Pad(_image, 32, 32, 32, 32, Rgba.White).Dispose();

    [Benchmark, BenchmarkCategory("Trim")]
    public void Trim_Managed() => ImageGeometry.Trim(_image, 3).Dispose();

    [Benchmark, BenchmarkCategory("Unsharp mask sigma 1.5, amount 1.5")]
    public void UnsharpMask_Managed() => GaussianBlur.Unsharpen(_image, 1.5f, 2, 1.5f).Dispose();

    [Benchmark, BenchmarkCategory("Convolve 3 x 3")]
    public void Convolve_Managed() => ImageFilters.Convolve(_image, [-1, -1, 0, -1, 1, 1, 0, 1, 1], 3).Dispose();

    [Benchmark, BenchmarkCategory("Median radius 1")]
    public void Median_Managed() => ImageFilters.Median(_image, 1).Dispose();

    [Benchmark, BenchmarkCategory("Sobel")]
    public void Sobel_Managed() => ImageFilters.Sobel(_image).Dispose();

    [Benchmark, BenchmarkCategory("Composite a quarter, multiply 0.7")]
    public void Composite_Managed() => ImageComposition.Composite(_image, _overlay, (int)Width / 4, (int)Height / 4, 0.7f, BlendMode.Multiply);

    [Benchmark, BenchmarkCategory("Mask")]
    public void Mask_Managed() => ImageComposition.Mask(_image, _mask);

    [Benchmark, BenchmarkCategory("Watermark 240 x 80, tiled")]
    public void Watermark_Managed() => ImageComposition.Watermark(_image, _mark, WatermarkPosition.Tiled, 40, 0.3f);

    [Benchmark, BenchmarkCategory("Histogram")]
    public ImageHistogram Histogram_Managed() => ImageHistogram.Of(_image);

    [Benchmark, BenchmarkCategory("Dominant colours, five")]
    public IReadOnlyList<DominantColour> DominantColours_Managed() => DominantColours.Of(_image);

    [Benchmark, BenchmarkCategory("Perceptual hash")]
    public ulong PerceptualHash_Managed() => PerceptualHash.Dct(_image);

    [Benchmark, BenchmarkCategory("Difference hash")]
    public ulong DifferenceHash_Managed() => PerceptualHash.Difference(_image);

    // The placeholders on the 100-pixel copy the pipeline hashes, and back to the pixels a page would show.
    [Benchmark, BenchmarkCategory("BlurHash 4 x 3 of 100 x 75")]
    public string BlurHash_Managed() => BlurHash.Encode(_placeholder);

    [Benchmark, BenchmarkCategory("ThumbHash of 100 x 75")]
    public byte[] ThumbHash_Managed() => ThumbHash.Encode(_placeholder);

    [Benchmark, BenchmarkCategory("BlurHash decode 32 x 32")]
    public void BlurHashDecode_Managed() => BlurHash.Decode(_blurHash).Dispose();

    [Benchmark, BenchmarkCategory("Smart crop by attention, a square")]
    public (int, int) SmartCropAttention_Managed() => SmartCrop.Find(_image, (int)Height, (int)Height);

    [Benchmark, BenchmarkCategory("Smart crop by entropy, a square")]
    public (int, int) SmartCropEntropy_Managed() => SmartCrop.Find(_image, (int)Height, (int)Height, SmartCropStrategy.Entropy);

    [Benchmark, BenchmarkCategory("ThumbHash decode")]
    public void ThumbHashDecode_Managed() => ThumbHash.Decode(_thumbHash).Dispose();

    private static PixelBuffer Ramped(PixelBuffer image)
    {
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
                row[x * 4 + 3] = (byte)(x * 255 / (image.Width - 1));
        }

        return image;
    }

    private delegate int NativeOperation(byte* rgba, nuint length, nint* output, nuint* outputLength);

    private (nint Pointer, nuint Length) Native(NativeOperation operation)
    {
        nint output;
        nuint length;
        NativeError.CheckResult(operation(_image.Pointer, (nuint)_image.ByteLength, &output, &length), "benchmark");
        return (output, length);
    }

    private static void Free((nint Pointer, nuint Length) buffer) => NativeImports.pragmatic_free_buffer(buffer.Pointer, buffer.Length);
}
