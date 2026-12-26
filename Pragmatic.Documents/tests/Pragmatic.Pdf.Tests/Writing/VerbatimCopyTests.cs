using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Pages;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Tests.Writing;

/// <summary>
///     An object copied into a split or a merge is written as the bytes its source holds, with only its references
///     renumbered; what a byte copy could carry over wrong goes through the object model instead.
/// </summary>
public class VerbatimCopyTests
{
    [Fact]
    public void Split_AnObjectOfThePage_IsWrittenAsItsBytesWithItsReferencesRenumbered()
    {
        // Spacing no writer of ours produces: only a byte copy leaves it in the output.
        var source = HandWritten("<</Kind/Original   /Note (keep 5 0 R as text) /Next 5 0 R /Odd [1 2   3]>>");

        var copy = Split(source);

        Assert.Contains("/Kind/Original   /Note (keep 5 0 R as text)", Encoding.Latin1.GetString(copy));
        var reader = PdfDocumentReader.Open(copy);
        var resources = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Pages[0].Attribute("Resources")));
        Assert.Equal("keep 5 0 R as text", Encoding.Latin1.GetString(Assert.IsType<PdfString>(resources["Note"]).Bytes.Span));
        var next = Assert.IsType<PdfDictionary>(reader.Resolve(resources["Next"]));
        Assert.Same(PdfBoolean.True, next["Leaf"]);
        Assert.Equal(3, Assert.IsType<PdfArray>(resources["Odd"]).Count);
    }

    [Fact]
    public void Split_AnObjectWithAStrayKeyword_IsWrittenAsTheParserReadsIt()
    {
        // The parser reads an unknown word where a value belongs as null; a byte copy would carry the word over.
        var source = HandWritten("<</Kind/Original   /Strange bogus /Next 5 0 R>>");

        var copy = Split(source);

        var text = Encoding.Latin1.GetString(copy);
        Assert.DoesNotContain("bogus", text);
        var reader = PdfDocumentReader.Open(copy);
        var resources = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Pages[0].Attribute("Resources")));
        Assert.Same(PdfNull.Instance, resources["Strange"]);
        Assert.Same(PdfBoolean.True, Assert.IsType<PdfDictionary>(reader.Resolve(resources["Next"]))["Leaf"]);
    }

    private static byte[] Split(byte[] source)
    {
        using var output = new MemoryStream();
        PdfPageAssembly.SplitTo(output, source, 1, 1);
        return output.ToArray();
    }

    /// <summary>A one-page file whose page takes object 4 as its resources and object 5 as a leaf it reaches.</summary>
    private static byte[] HandWritten(string resources)
    {
        string[] bodies =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources 4 0 R >>",
            resources,
            "<< /Leaf true >>",
        ];
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Length; i++)
        {
            offsets.Add(file.Length);
            file.Append(i + 1).Append(" 0 obj\n").Append(bodies[i]).Append("\nendobj\n");
        }

        var xref = file.Length;
        file.Append("xref\n0 ").Append(bodies.Length + 1).Append("\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            file.Append(offset.ToString("D10")).Append(" 00000 n \n");
        file.Append("trailer\n<< /Size ").Append(bodies.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());
    }
}
