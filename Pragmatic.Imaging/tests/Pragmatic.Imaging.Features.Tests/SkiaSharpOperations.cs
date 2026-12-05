using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>
///     SkiaSharp has no operation of these names: each cell is drawn the way a Skia application draws it, onto a canvas
///     with a transform, a colour filter or an image filter.
/// </summary>
[FeatureLibrary("SkiaSharp")]
public class SkiaSharpOperations
{
    [Fact, Feature("Operations", "Crop")]
    public void Skia_Crops()
    {
        using var source = SkiaPixels.From(Sources.Photo);
        using var subset = new SKBitmap();
        Expect.That(source.ExtractSubset(subset, SKRectI.Create(8, 6, 32, 24)), "SkiaSharp did not extract the subset.");
        Expect.Same(SkiaPixels.To(subset), Expected.Crop(Sources.Photo, 8, 6, 32, 24), "crop");
    }

    [Fact, Feature("Operations", "Rotate a quarter turn")]
    public void Skia_RotatesAQuarterTurn() =>
        Expect.Same(Draw(Sources.Height, Sources.Width, canvas =>
        {
            canvas.Translate(Sources.Height, 0);
            canvas.RotateDegrees(90);
        }), Expected.RotateClockwise(Sources.Photo), "rotate 90");

    [Fact, Feature("Operations", "Flip horizontally")]
    public void Skia_FlipsHorizontally() =>
        Expect.Same(Draw(Sources.Width, Sources.Height, canvas => canvas.Scale(-1, 1, Sources.Width / 2f, 0)),
            Expected.FlipHorizontal(Sources.Photo), "flip");

    [Fact, Feature("Operations", "Resize to half")]
    public void Skia_ResizesToHalf()
    {
        using var source = SkiaPixels.From(Sources.Photo);
        var info = new SKImageInfo(Sources.Width / 2, Sources.Height / 2, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var resized = source.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidOperationException("SkiaSharp did not resize.");
        Expect.Close(SkiaPixels.To(resized), Expected.HalfSize(Sources.Photo), Expect.LossySsim, "resize");
    }

    [Fact, Feature("Operations", "Greyscale")]
    public void Skia_MakesGreyscale()
    {
        // The BT.601 weights in a colour matrix, as SkiaSharp's own samples build a greyscale filter.
        float[] matrix =
        [
            0.299f, 0.587f, 0.114f, 0, 0,
            0.299f, 0.587f, 0.114f, 0, 0,
            0.299f, 0.587f, 0.114f, 0, 0,
            0, 0, 0, 1, 0,
        ];
        using var filter = SKColorFilter.CreateColorMatrix(matrix);
        var grey = Draw(Sources.Width, Sources.Height, _ => { }, paint => paint.ColorFilter = filter);
        Expect.That(Expected.IsGrey(grey), "The greyscale image is not grey.");
        Expect.Close(grey, Expected.Greyscale(Sources.Photo), Expect.LossySsim, "greyscale");
    }

    [Fact, Feature("Operations", "Gaussian blur")]
    public void Skia_BlursGaussian()
    {
        using var blur = SKImageFilter.CreateBlur(2, 2, SKShaderTileMode.Clamp);
        var blurred = Draw(Sources.Width, Sources.Height, _ => { }, paint => paint.ImageFilter = blur);
        Expect.Close(blurred, Expected.GaussianBlur(Sources.Photo, 2), Expect.LossySsim, "blur");
    }

    private static RgbaImage Draw(int width, int height, Action<SKCanvas> transform, Action<SKPaint>? configure = null)
    {
        using var source = SkiaPixels.From(Sources.Photo);
        using var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(target))
        {
            canvas.Clear(SKColors.Transparent);
            transform(canvas);
            using var paint = new SKPaint();
            configure?.Invoke(paint);
            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        }

        return SkiaPixels.To(target);
    }
}
