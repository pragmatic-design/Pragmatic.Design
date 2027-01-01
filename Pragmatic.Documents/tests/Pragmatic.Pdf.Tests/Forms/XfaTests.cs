using Pragmatic.Pdf.Tests.Reading;
using UglyToad.PdfPig.AcroForms.Fields;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Forms.FieldFormatTests;

namespace Pragmatic.Pdf.Tests.Forms;

/// <summary>
///     XFA forms PyMuPDF wrote (<c>Fixtures/make-form-fixtures.py</c>): detected, their packets and data read; a static form
///     filled through its AcroForm fallback; the XFA removed on request, leaving the AcroForm every reader shows; a dynamic
///     form, which has no fallback, told apart.
/// </summary>
public class XfaTests
{
    private static byte[] Static => ReaderTests.Bytes("form-xfa-pymupdf.pdf");

    private static byte[] Dynamic => ReaderTests.Bytes("form-xfa-dynamic-pymupdf.pdf");

    [Fact]
    public void A_static_xfa_form_is_read_with_its_packets_data_and_fallback()
    {
        var xfa = Ok(Open(Static).ReadXfa());

        Assert.Equal(["template", "datasets"], xfa.Packets);
        Assert.False(xfa.Dynamic);
        Assert.True(xfa.HasAcroFormFallback);
        Assert.Contains("<name>Ada Lovelace</name>", xfa.Datasets, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dynamic_xfa_form_has_no_fallback_to_fill()
    {
        var document = Open(Dynamic);
        var xfa = Ok(document.ReadXfa());

        Assert.True(xfa.Dynamic);
        Assert.False(xfa.HasAcroFormFallback);
        Assert.Empty(Ok(document.ReadFields()));
        Assert.True(document.FillFields(new Dictionary<string, string?> { ["form1[0].name[0]"] = "x" }).TryGetError1(out var error));
        Assert.Equal(PdfFieldFailure.NotFound, error.Failure);
    }

    [Fact]
    public void A_document_without_xfa_reads_none_and_removing_it_changes_nothing()
    {
        var sheet = Sheets(1);
        var document = Open(sheet);

        var xfa = Ok(document.ReadXfa());
        Ok(document.RemoveXfa());

        Assert.Empty(xfa.Packets);
        Assert.False(xfa.Dynamic);
        Assert.Null(xfa.Datasets);
        Assert.Equal(sheet, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void A_static_xfa_form_fills_through_its_fallback_and_removing_the_xfa_leaves_the_acroform()
    {
        var document = Open(Static);
        Done(document.FillFields(new Dictionary<string, string?> { ["form1[0].name[0]"] = "Alan Turing" }));
        Assert.True(Ok(document.ReadXfa()).Packets.Count > 0, "a fill removed the XFA");

        Ok(document.RemoveXfa());
        var saved = Ok(document.SaveIncremental());

        var reopened = Open(saved);
        Assert.Empty(Ok(reopened.ReadXfa()).Packets);
        Assert.Equal([("form1[0].name[0]", "Alan Turing"), ("form1[0].city[0]", "Arlington")], Ok(reopened.ReadFields()).Select(f => (f.Name, f.Value)));
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
        Assert.True(pig.TryGetForm(out var form));
        var texts = form.Fields.SelectMany(Terminal).OfType<AcroTextField>().Select(f => f.Value).ToList();
        Assert.Equal(["Alan Turing", "Arlington"], texts);
    }

    // The fields under a field, PdfPig listing only the roots of the tree.
    private static IEnumerable<AcroFieldBase> Terminal(AcroFieldBase field)
        => field is AcroNonTerminalField parent ? parent.Children.SelectMany(Terminal) : [field];

    [Fact]
    public void Removing_a_dynamic_xfa_form_drops_the_request_for_an_xfa_processor()
    {
        var document = Open(Dynamic);

        Ok(document.RemoveXfa());

        var xfa = Ok(Open(Ok(document.SaveIncremental())).ReadXfa());
        Assert.Empty(xfa.Packets);
        Assert.False(xfa.Dynamic);
    }
}
