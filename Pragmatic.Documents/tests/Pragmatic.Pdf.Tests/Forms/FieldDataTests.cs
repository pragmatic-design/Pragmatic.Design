using System.Text;
using Pragmatic.Pdf.Tests.Reading;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Forms.FieldFormatTests;

namespace Pragmatic.Pdf.Tests.Forms;

/// <summary>
///     A form's values exported to FDF and XFDF and imported into another copy of the form: every value comes back, the
///     empty ones included; names follow the field tree; data that is neither format, or names a field the form lacks, fails
///     the import and changes nothing.
/// </summary>
public class FieldDataTests
{
    private static byte[] Formats => ReaderTests.Bytes("form-formats-pymupdf.pdf");

    private static readonly Dictionary<string, string?> Filled = new()
    {
        ["amount"] = "99.5", ["extra"] = null, ["rate"] = "0.2", ["due"] = "2027-01-01", ["quantity"] = "12",
        ["code"] = "ZZ9", ["pin"] = "1111", ["note"] = "Città\nsecond line", ["payment"] = "transfer",
    };

    [Theory]
    [InlineData(PdfFieldDataFormat.Fdf)]
    [InlineData(PdfFieldDataFormat.Xfdf)]
    public void Every_value_exported_is_imported_into_another_copy_of_the_form(PdfFieldDataFormat format)
    {
        var source = Open(Formats);
        Done(source.FillFields(Filled));
        var expected = Ok(source.ReadFields()).Select(f => (f.Name, f.Value)).ToList();

        var data = Ok(source.ExportFieldValues(format));
        var target = Open(Formats);
        Done(target.ImportFieldValues(data));

        Assert.Equal(expected, Ok(target.ReadFields()).Select(f => (f.Name, f.Value)));
        Assert.Contains(expected, f => f is { Name: "extra", Value: null });
    }

    [Fact]
    public void The_files_name_fields_by_the_field_tree()
    {
        var document = Open(ReaderTests.Bytes("form-xfa-pymupdf.pdf"));

        var xfdf = Encoding.UTF8.GetString(Ok(document.ExportFieldValues(PdfFieldDataFormat.Xfdf)));
        var fdf = Encoding.Latin1.GetString(Ok(document.ExportFieldValues(PdfFieldDataFormat.Fdf)));

        Assert.Contains("<xfdf ", xfdf, StringComparison.Ordinal);
        Assert.Contains(" xmlns=\"http://ns.adobe.com/xfdf/\"", xfdf, StringComparison.Ordinal);
        Assert.Contains("<field name=\"form1[0]\"><field name=\"name[0]\"><value>Grace Hopper</value></field>", xfdf, StringComparison.Ordinal);
        Assert.StartsWith("%FDF-1.2", fdf, StringComparison.Ordinal);
        Assert.Contains("/T (form1[0])", fdf, StringComparison.Ordinal);
        Assert.Contains("/T (name[0])", fdf, StringComparison.Ordinal);
    }

    [Fact]
    public void An_xfdf_another_tool_writes_with_dotted_names_imports()
    {
        var document = Open(ReaderTests.Bytes("form-xfa-pymupdf.pdf"));
        var xfdf = """
            <?xml version="1.0" encoding="UTF-8"?>
            <xfdf xmlns="http://ns.adobe.com/xfdf/" xml:space="preserve">
              <fields>
                <field name="form1[0].name[0]"><value>Alan Turing</value></field>
                <field name="form1[0]"><field name="city[0]"><value>Wilmslow</value></field></field>
              </fields>
              <f href="form.pdf"/>
            </xfdf>
            """;

        Done(document.ImportFieldValues(Encoding.UTF8.GetBytes(xfdf)));

        Assert.Equal(["Alan Turing", "Wilmslow"], Ok(document.ReadFields()).Select(f => f.Value));
    }

    [Theory]
    [InlineData("not a form file")]
    [InlineData("<html><body/></html>")]
    [InlineData("<xfdf xmlns=\"http://ns.adobe.com/xfdf/\"><fields><field name=\"a\"><value>x</value>")]
    [InlineData("%FDF-1.2\n1 0 obj\n<< /Something 1 >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF")]
    [InlineData("<!DOCTYPE xfdf [<!ENTITY e \"x\">]><xfdf xmlns=\"http://ns.adobe.com/xfdf/\"><fields/></xfdf>")]
    public void Data_that_is_not_fdf_or_xfdf_fails_the_import_and_changes_nothing(string data)
    {
        var document = Open(Formats);

        var imported = document.ImportFieldValues(Encoding.UTF8.GetBytes(data));

        Assert.True(imported.TryGetError1(out var error), "the data was taken");
        Assert.Equal(PdfFieldFailure.MalformedData, error.Failure);
        Assert.Equal(Formats, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void A_file_naming_a_field_the_form_lacks_fails_the_import_and_changes_nothing()
    {
        var document = Open(Formats);
        var fdf = "%FDF-1.2\n1 0 obj\n<< /FDF << /Fields [ << /T (amount) /V (5) >> << /T (ghost) /V (x) >> ] >> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n";

        var imported = document.ImportFieldValues(Encoding.Latin1.GetBytes(fdf));

        Assert.True(imported.TryGetError1(out var error));
        Assert.Equal((PdfFieldFailure.NotFound, "ghost"), (error.Failure, error.Field));
        Assert.Equal(Formats, Ok(document.SaveIncremental()));
    }
}
