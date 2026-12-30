using Pragmatic.Imaging.Codecs;
using Pragmatic.Testing.Visual;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     A page drawn here held to PDFium's drawing of it, colour by colour: the mean difference of the red, green and blue
///     channels over the page, 0 to 255, each pixel against the closest of PDFium's within one pixel, and the largest mean
///     over any 16-pixel square, half overlapping the next. A luma SSIM would pass a red drawn where PDFium draws a green of
///     the same lightness; these do not.
/// </summary>
internal static class PdfiumColours
{
    private const int Tile = 16;

    /// <summary>
    ///     Renders page 1 here and with PDFium at <paramref name="dpi" />, and fails, writing both images where the message
    ///     says, when the page differs by more than <paramref name="meanLimit" /> or one square by more than
    ///     <paramref name="tileLimit" />. PDFium always draws annotations; ours does when <paramref name="annotations" /> says.
    /// </summary>
    public static void AssertLikePdfium(byte[] pdf, string name, ITestOutputHelper output, double meanLimit, double tileLimit, int dpi = 72,
        bool annotations = false)
    {
        using var ours = Render(pdf, new PdfPageRenderOptions { Dpi = dpi, Annotations = annotations });
        var reference = PdfPageRasterizer.Render(pdf, 0, dpi);
        var actual = ToRgba(ours);
        Assert.Equal((reference.Width, reference.Height), (actual.Width, actual.Height));
        var (mean, worst, at) = Compare(actual, reference);
        var (x, y) = WorstPixel(actual, reference);
        output.WriteLine($"{name}: mean {mean:F2}, worst square {worst:F2} at {at} against PDFium; most apart at ({x}, {y}): ours {Pixel(actual, x, y)}, " +
                         $"PDFium {Pixel(reference, x, y)}");
        if (mean <= meanLimit && worst <= tileLimit)
            return;
        var directory = Path.Combine(AppContext.BaseDirectory, "artifacts", "paint");
        Directory.CreateDirectory(directory);
        DiagnosticPng.Write(actual, Path.Combine(directory, name + ".ours.png"));
        DiagnosticPng.Write(reference, Path.Combine(directory, name + ".pdfium.png"));
        Assert.Fail($"{name}: mean difference {mean:F2} (at most {meanLimit}), {worst:F2} in the square at {at} (at most {tileLimit}) against PDFium; " +
                    $"both images are in {directory}.");
    }

    private static (double Mean, double Worst, (int X, int Y) At) Compare(RgbaImage actual, RgbaImage reference)
    {
        var total = 0.0;
        for (var i = 0; i < actual.Pixels.Length; i += 4)
            total += Difference(actual, reference, i);
        var worst = (0.0, (0, 0));
        for (var top = 0; top + Tile <= actual.Height; top += Tile / 2)
            for (var left = 0; left + Tile <= actual.Width; left += Tile / 2)
            {
                var sum = 0.0;
                for (var y = top; y < top + Tile; y++)
                    for (var x = left; x < left + Tile; x++)
                        sum += Difference(actual, reference, (y * actual.Width + x) * 4);
                if (sum / (Tile * Tile) > worst.Item1)
                    worst = (sum / (Tile * Tile), (left, top));
            }

        return (total / (actual.Width * actual.Height), worst.Item1, worst.Item2);
    }

    private static (int X, int Y) WorstPixel(RgbaImage actual, RgbaImage reference)
    {
        var (worst, at) = (-1.0, 0);
        for (var i = 0; i < actual.Pixels.Length; i += 4)
        {
            var difference = Difference(actual, reference, i);
            if (difference > worst)
                (worst, at) = (difference, i / 4);
        }

        return (at % actual.Width, at / actual.Width);
    }

    private static string Pixel(RgbaImage image, int x, int y)
    {
        var at = (y * image.Width + x) * 4;
        return $"({image.Pixels[at]}, {image.Pixels[at + 1]}, {image.Pixels[at + 2]})";
    }

    // How far a pixel of ours is from PDFium's nearest match within one pixel of it: the mean of the three channels'
    // differences. PDFium colours a pixel a shape's edge touches, where this renderer asks whether its centre is inside, so
    // an edge a pixel apart is not a difference; a wrong colour has no match anywhere near.
    private static double Difference(RgbaImage ours, RgbaImage reference, int at)
    {
        var (x, y) = (at / 4 % ours.Width, at / 4 / ours.Width);
        var best = double.MaxValue;
        for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                var (nx, ny) = (x + dx, y + dy);
                if (nx < 0 || ny < 0 || nx >= ours.Width || ny >= ours.Height)
                    continue;
                var other = (ny * ours.Width + nx) * 4;
                best = Math.Min(best, (Math.Abs(ours.Pixels[at] - reference.Pixels[other]) + Math.Abs(ours.Pixels[at + 1] - reference.Pixels[other + 1])
                                       + Math.Abs(ours.Pixels[at + 2] - reference.Pixels[other + 2])) / 3.0);
            }

        return best;
    }

    private static RgbaImage ToRgba(PixelBuffer image)
    {
        var pixels = new byte[image.Width * image.Height * 4];
        for (var y = 0; y < image.Height; y++)
            image.Row(y).CopyTo(pixels.AsSpan(y * image.Width * 4));
        return new RgbaImage(image.Width, image.Height, pixels);
    }
}
