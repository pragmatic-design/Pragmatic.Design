using System.Text.Json;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Result;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     Forms filled here and read back by PyMuPDF (MuPDF) in the pinned image, a reader that shares no code with this library:
///     the values MuPDF reads, the text it extracts from the appearances it draws, and ink in every box. One form is added here
///     (a radio group, a comb, a password and a rich-text field), the other two were written by PyMuPDF
///     (<c>make-form-fixtures.py</c> in Pragmatic.Pdf.Tests).
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyMuPdfFormTests(PyHankoFixture pyHanko)
{
    private static readonly PdfRectangle[] Sizes = [new(72, 600, 88, 616), new(112, 600, 128, 616), new(152, 600, 168, 616)];

    [Fact]
    public async Task Added_kinds_read_back_in_mupdf_with_their_appearances()
    {
        var blank = PdfRenderer.Render(new DocumentBuilder().Page(p => p.Text(" ")).Build());
        var document = PdfDocument.Open(blank).Value;
        PdfFieldDefinition[] kinds =
        [
            new() { Name = "size", Type = PdfFieldType.RadioButton, Page = 1, Options = ["S", "M", "L"], Buttons = Sizes, Value = "M" },
            new() { Name = "code", Type = PdfFieldType.Text, Page = 1, Bounds = new(72, 700, 252, 724), MaxLength = 6, Comb = true },
            new() { Name = "pin", Type = PdfFieldType.Text, Page = 1, Bounds = new(300, 700, 480, 724), Password = true },
            new() { Name = "note", Type = PdfFieldType.Text, Page = 1, Bounds = new(72, 640, 480, 690), Multiline = true, RichText = true },
        ];
        Assert.True(document.AddFields(kinds).IsSuccess);
        Assert.Null(Failure(document.FillFields(new Dictionary<string, string?> { ["size"] = "L", ["code"] = "XY7890", ["pin"] = "0000", ["note"] = "Hello" })));

        var fields = await Fields(document.SaveIncremental().Value);

        var size = fields.Where(f => f.GetProperty("name").GetString() == "size").ToList();
        Assert.Equal(3, size.Count);
        Assert.All(size, f => Assert.Equal("RadioButton", f.GetProperty("type").GetString()));
        Assert.Equal(["S", "M", "L"], size.Select(f => f.GetProperty("on").GetString()));
        // MuPDF reads a radio button's value per widget, as the state it shows: only the third is on.
        Assert.Equal(["Off", "Off", "L"], size.Select(f => f.GetProperty("value").GetString()));
        // MuPDF draws the circle of every button and the dot of the one that is on, which is the only one with more ink.
        var ink = size.Select(f => f.GetProperty("ink").GetInt32()).ToList();
        Assert.True(ink[2] > ink[0] && ink[2] > ink[1], $"ink {string.Join(", ", ink)}");

        var byName = fields.Where(f => f.GetProperty("type").GetString() == "Text").ToDictionary(f => f.GetProperty("name").GetString()!);
        Assert.Equal("XY7890", byName["code"].GetProperty("value").GetString());
        Assert.Equal("XY7890", NoSpaces(byName["code"].GetProperty("text").GetString()));
        Assert.Equal("0000", byName["pin"].GetProperty("value").GetString());
        Assert.Equal("****", byName["pin"].GetProperty("text").GetString());
        Assert.Equal("Hello", byName["note"].GetProperty("text").GetString());
        Assert.All(byName.Values, f => Assert.True(f.GetProperty("ink").GetInt32() > 0, f.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task Formatted_fields_show_the_formatted_value_in_mupdf_and_keep_the_raw_one()
    {
        var document = PdfDocument.Open(Fixture("form-formats-pymupdf.pdf")).Value;
        Assert.Null(Failure(document.FillFields(new Dictionary<string, string?>
        {
            ["amount"] = "98765.4", ["extra"] = "-3", ["rate"] = "0.5", ["due"] = "2027-01-31", ["payment"] = "cash",
        })));

        var fields = await Fields(document.Save().Value);
        var byName = fields.Where(f => f.GetProperty("type").GetString() == "Text").ToDictionary(f => f.GetProperty("name").GetString()!);

        Assert.Equal(("98765.4", "€ 98,765.40"), Read(byName["amount"]));
        Assert.Equal(("-3", "(3,00)"), Read(byName["extra"]));
        Assert.Equal(("0.5", "50.0%"), Read(byName["rate"]));
        Assert.Equal(("2027-01-31", "31/01/2027"), Read(byName["due"]));
        var payment = fields.Where(f => f.GetProperty("name").GetString() == "payment").ToList();
        // The fixture's buttons are in the states 0, 1 and 2, exporting card, cash and transfer.
        Assert.Equal(["Off", "1", "Off"], payment.Select(f => f.GetProperty("value").GetString()));
    }

    [Fact]
    public async Task An_xfa_form_filled_through_its_fallback_reads_in_mupdf_once_the_xfa_is_removed()
    {
        var document = PdfDocument.Open(Fixture("form-xfa-pymupdf.pdf")).Value;
        Assert.Null(Failure(document.FillFields(new Dictionary<string, string?> { ["form1[0].name[0]"] = "Alan Turing" })));
        Assert.True(document.RemoveXfa().IsSuccess);

        var fields = await Fields(document.Save().Value);

        Assert.Equal([("form1[0].name[0]", "Alan Turing", "Alan Turing"), ("form1[0].city[0]", "Arlington", "Arlington")],
            fields.Select(f => (f.GetProperty("name").GetString(), f.GetProperty("value").GetString(), f.GetProperty("text").GetString())));
    }

    private async Task<List<JsonElement>> Fields(byte[] pdf)
        => [.. (await pyHanko.ExtractionAsync("fields", ["{file.pdf}"], ("file.pdf", pdf))).GetProperty("fields").EnumerateArray()];

    private static (string?, string?) Read(JsonElement field) => (field.GetProperty("value").GetString(), field.GetProperty("text").GetString());

    private static string NoSpaces(string? text) => string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));

    private static string? Failure(VoidResult<PdfFieldError, PdfReadError> result)
        => result.TryGetError1(out var field) ? field.Reason : result.TryGetError2(out var read) ? read.Reason : null;

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}
