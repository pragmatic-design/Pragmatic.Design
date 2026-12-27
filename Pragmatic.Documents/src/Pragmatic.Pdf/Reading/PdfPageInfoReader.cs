using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>The <see cref="PdfPageInfo" /> of every page of a read file: its boxes and rotation, inherited ones included.</summary>
internal static class PdfPageInfoReader
{
    // ISO 32000-2 §7.7.3.3 gives MediaBox no default; readers take US Letter, as PDF 1.0 did.
    private static readonly PdfRectangle Letter = new(0, 0, 612, 792);

    public static PdfPageInfo[] Read(PdfDocumentReader reader)
    {
        var pages = reader.Pages;
        var infos = new PdfPageInfo[pages.Count];
        for (var i = 0; i < pages.Count; i++)
        {
            var page = pages[i];
            var media = Box(reader, page.Attribute("MediaBox")) ?? Letter;
            var crop = Box(reader, page.Attribute("CropBox")) is { } c ? Intersect(c, media) : media;
            infos[i] = new PdfPageInfo
            {
                Number = i + 1,
                MediaBox = media,
                CropBox = crop,
                Rotation = Rotation(reader, page.Attribute("Rotate")),
            };
        }

        return infos;
    }

    private static PdfRectangle? Box(PdfDocumentReader reader, PdfObject? value)
    {
        if (reader.Resolve(value) is not PdfArray { Count: 4 } array)
            return null;
        Span<double> corners = stackalloc double[4];
        for (var i = 0; i < 4; i++)
        {
            if (reader.Resolve(array[i]) is not PdfNumber number || !double.IsFinite(number.Value))
                return null;
            corners[i] = number.Value;
        }

        var box = PdfRectangle.FromCorners(corners[0], corners[1], corners[2], corners[3]);
        return box.Width > 0 && box.Height > 0 ? box : null;
    }

    /// <summary>The crop box within the media box, as §14.11.2 says it is shown; the media box when the two do not meet.</summary>
    private static PdfRectangle Intersect(PdfRectangle crop, PdfRectangle media)
    {
        var left = Math.Max(crop.Left, media.Left);
        var bottom = Math.Max(crop.Bottom, media.Bottom);
        var right = Math.Min(crop.Right, media.Right);
        var top = Math.Min(crop.Top, media.Top);
        return right > left && top > bottom ? new PdfRectangle(left, bottom, right, top) : media;
    }

    /// <summary>/Rotate as 0, 90, 180 or 270: a negative angle turned the other way, one not a multiple of 90 ignored.</summary>
    private static int Rotation(PdfDocumentReader reader, PdfObject? value)
    {
        if (reader.Resolve(value) is not PdfNumber number || Math.Abs(number.Value) > int.MaxValue || number.Value != Math.Floor(number.Value))
            return 0;
        var degrees = (int)(((long)number.Value % 360 + 360) % 360);
        return degrees % 90 == 0 ? degrees : 0;
    }
}
