using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Structure;

/// <summary>
///     The structure tree of a file another producer could have written (ISO 32000-1 §14.7, §14.8): element types mapped to the
///     standard ones through the role map, marked content named by MCID directly, through a marked-content reference and
///     through the page's property list, an artifact's text kept out even inside marked content, an element listed twice or inside itself read once, and a
///     file with no tree.
/// </summary>
public class StructureTreeTests
{
    private const string Content =
        "BT /F1 12 Tf 72 700 Td /P <</MCID 0>> BDC (Hello) Tj /Artifact BMC (Footer) Tj EMC EMC "
        + "/Span <</MCID 1>> BDC ( world) Tj EMC "
        + "0 -20 Td /P /MC2 BDC (Second) Tj EMC ET";

    /// <summary>
    ///     A heading of a custom type (Heading → Para → P), whose kids are MCID 0, a span reached through an MCR, MCID 2 named
    ///     through /Properties, and itself; a second top-level entry naming the same span.
    /// </summary>
    private static byte[] Tagged()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var file = writer.File;
            var font = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica").Set("Encoding", "WinAnsiEncoding"));
            var contents = file.WriteStream(new PdfDictionary(), Encoding.Latin1.GetBytes(Content), PdfCompression.None);
            var page = writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font)).Set("Properties", new PdfDictionary().Set("MC2", new PdfDictionary().Set("MCID", 2))))
                .Set("Contents", contents)
                .Set("StructParents", 0));

            var root = file.Allocate();
            var heading = file.Allocate();
            var span = file.Allocate();
            file.Write(span, new PdfDictionary().Set("Type", "StructElem").Set("S", "Span").Set("P", heading)
                .Set("K", new PdfDictionary().Set("Type", "MCR").Set("Pg", page).Set("MCID", 1)));
            file.Write(heading, new PdfDictionary().Set("Type", "StructElem").Set("S", "Heading").Set("P", root).Set("Pg", page)
                .SetText("T", "The title").SetText("Alt", "Alternative").SetText("ActualText", "Actual").SetText("Lang", "it-IT").SetText("ID", "h-1")
                .Set("K", new PdfArray().Add(0).Add(span).Add(2).Add(heading)));
            file.Write(root, new PdfDictionary().Set("Type", "StructTreeRoot")
                .Set("K", new PdfArray().Add(heading).Add(span))
                .Set("RoleMap", new PdfDictionary().Set("Heading", "Para").Set("Para", "P")));
            writer.Catalog.Set("StructTreeRoot", root).Set("MarkInfo", new PdfDictionary().Set("Marked", PdfBoolean.True)).SetText("Lang", "en-GB");
            writer.Finish();
        }

        return output.ToArray();
    }

    [Fact]
    public void A_custom_type_is_mapped_through_the_role_map_and_its_entries_are_read()
    {
        var tree = Ok(Open(Tagged()).ReadStructure());

        Assert.True(tree.IsTagged);
        Assert.Equal("en-GB", tree.Language);
        var heading = tree.Elements[0];
        Assert.Equal("Heading", heading.Type);
        Assert.Equal("P", heading.StandardType);
        Assert.Equal("The title", heading.Title);
        Assert.Equal("Alternative", heading.Alt);
        Assert.Equal("Actual", heading.ActualText);
        Assert.Equal("it-IT", heading.Language);
        Assert.Equal("h-1", heading.Id);
        Assert.Equal(1, heading.Page);
    }

    [Fact]
    public void Marked_content_is_found_by_mcid_through_a_reference_and_through_the_property_list()
    {
        var heading = Ok(Open(Tagged()).ReadStructure()).Elements[0];

        Assert.Equal([new PdfMarkedContent { Page = 1, Mcid = 0 }, new PdfMarkedContent { Page = 1, Mcid = 2 }], heading.Content);
        var span = Assert.Single(heading.Children);
        Assert.Equal([new PdfMarkedContent { Page = 1, Mcid = 1 }], span.Content);
        Assert.Equal(" world", span.Text);
        Assert.Equal("Hello world\nSecond", heading.Text);
        Assert.DoesNotContain("Footer", heading.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_element_inside_itself_or_listed_twice_is_read_once()
    {
        var tree = Ok(Open(Tagged()).ReadStructure());

        // The heading lists itself among its kids, and the root lists the span the heading already holds.
        Assert.Single(tree.Elements);
        Assert.Single(tree.Elements[0].Children);
    }

    [Fact]
    public void A_file_without_a_structure_tree_reads_as_untagged_and_empty()
    {
        var tree = Ok(Open(Sheets(1)).ReadStructure());

        Assert.False(tree.IsTagged);
        Assert.Null(tree.Language);
        Assert.Empty(tree.Elements);
    }
}
