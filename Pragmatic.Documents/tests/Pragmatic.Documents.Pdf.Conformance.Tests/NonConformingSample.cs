using System.Globalization;
using System.Text;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     A file as an older producer writes it, far from PDF/A: two standard fonts it does not embed (one in the WinAnsi
///     encoding, one in the font's own Standard encoding, so the curly apostrophe sits where WinAnsi has the straight one), a
///     script run on opening, a link and a hidden note that do not print, no output intent and no XMP. Written as text, with
///     its cross-reference table counted here.
/// </summary>
internal static class NonConformingSample
{
    /// <summary>The file, with <paramref name="extraFont" /> (a font dictionary) added to the page as <c>/F3</c> when given.</summary>
    public static byte[] Build(string? extraFont = null)
    {
        var content = "BT /F1 24 Tf 72 720 Td (Archive me, café) Tj ET\n"
                      + "BT /F2 18 Tf 72 680 Td (it's Times) Tj ET\n"
                      + (extraFont is null ? "" : "BT /F3 18 Tf 72 640 Td (abc) Tj ET\n")
                      + "0 0 1 rg 72 560 200 50 re f\n";
        var fonts = "/F1 5 0 R /F2 8 0 R" + (extraFont is null ? "" : " /F3 12 0 R");
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /OpenAction 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << {fonts} >> >> /Contents 4 0 R /Annots [7 0 R 9 0 R] >>",
            Stream(content),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /S /JavaScript /JS (app.alert\\(1\\)) >>",
            "<< /Type /Annot /Subtype /Link /Rect [72 560 272 610] /Border [0 0 0] /A << /S /URI /URI (https://example.com/) >> >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Times-Roman >>",
            "<< /Type /Annot /Subtype /Text /Rect [400 700 420 720] /F 2 /Contents (A note) /AP << /N 10 0 R >> >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 20 20] /Length 24 >>\nstream\n1 1 0 rg 0 0 20 20 re f\n\nendstream",
            "<< /Title (Non-conforming) /Creator (A hand-written producer) /Producer (A hand-written producer) /CreationDate (D:20260101120000Z) >>",
            extraFont ?? "null",
        ];

        var text = new StringBuilder("%PDF-1.4\n%âãÏÓ\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(text.ToString()));
            text.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = Encoding.Latin1.GetByteCount(text.ToString());
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /Info 11 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    private static string Stream(string content)
        => $"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream";
}
