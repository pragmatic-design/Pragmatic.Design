using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     A page drawn to 8-bit RGBA: its crop box, turned clockwise by its rotation (ISO 32000-1 §14.11.2, §7.7.3.3), scaled to
///     the options' resolution or size, on white, with the page's content drawn on it, and its annotations over it when the
///     options ask.
/// </summary>
internal static class PdfPageRenderer
{
    public static PixelBuffer Render(PdfDocumentReader reader, PdfPage page, PdfPageInfo info, PdfPageRenderOptions options)
    {
        var crop = info.CropBox;
        var turned = info.Rotation is 90 or 270;
        var (shownWidth, shownHeight) = turned ? (crop.Height, crop.Width) : (crop.Width, crop.Height);
        // §14.11.2.1: a unit of user space is UserUnit points, 1 by default; the scale is in pixels a unit.
        var unit = reader.Resolve(page.Dictionary["UserUnit"]) is PdfNumber { Value: > 0 and < 75_000 } userUnit ? userUnit.Value : 1;
        var scale = Scale(options, shownWidth * unit, shownHeight * unit) * unit;
        var width = Pixels(shownWidth * scale);
        var height = Pixels(shownHeight * scale);
        if ((long)width * height * 4 > reader.Budget.Limits.MaxDecodedLength)
            throw new PdfLimitException(PdfReadLimit.DecodedLength,
                $"A page of {width} x {height} pixels needs more than the {reader.Budget.Limits.MaxDecodedLength} bytes the decoded-length limit allows.");

        var image = new PixelBuffer(width, height);
        try
        {
            image.Pixels.Fill(255);
            var resources = reader.Resolve(page.Attribute("Resources")) as PdfDictionary;
            var matrix = PageMatrix(crop, info.Rotation, (float)scale);
            new ContentRenderer(reader, image).Render(PdfPageContent.Read(reader, page), resources, matrix);
            if (options.Annotations)
                AnnotationAppearances.Draw(reader, page, image, matrix);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static double Scale(PdfPageRenderOptions options, double width, double height) => (options.Width, options.Height) switch
    {
        ({ } w, { } h) => Math.Min(w / width, h / height),
        ({ } w, null) => w / width,
        (null, { } h) => h / height,
        _ => options.Dpi / 72,
    };

    private static int Pixels(double length) => (int)Math.Clamp(Math.Round(length), 1, int.MaxValue);

    // User space to pixels: the crop box's top-left corner to the origin, y downwards, scaled; then turned clockwise.
    private static Matrix3x2 PageMatrix(PdfRectangle crop, int rotation, float scale)
    {
        var upright = new Matrix3x2(scale, 0, 0, -scale, (float)(-crop.Left * scale), (float)(crop.Top * scale));
        var width = (float)(crop.Width * scale);
        var height = (float)(crop.Height * scale);
        var turn = rotation switch
        {
            90 => new Matrix3x2(0, 1, -1, 0, height, 0),
            180 => new Matrix3x2(-1, 0, 0, -1, width, height),
            270 => new Matrix3x2(0, -1, 1, 0, 0, width),
            _ => Matrix3x2.Identity,
        };
        return upright * turn;
    }
}
