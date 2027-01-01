using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Tests.Reading;
using UglyToad.PdfPig.AcroForms.Fields;
using static Pragmatic.Pdf.Tests.Forms.FieldFormatTests;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Forms;

/// <summary>
///     Radio groups with kids, comb, password and rich-text fields: added here and filled, filled on another producer's form,
///     read back here and by PdfPig, and drawn where they are by this library's renderer.
/// </summary>
public class FieldKindsTests
{
    private static readonly PdfRectangle Code = new(72, 700, 252, 724);
    private static readonly PdfRectangle Pin = new(300, 700, 480, 724);
    private static readonly PdfRectangle Note = new(72, 640, 480, 690);
    private static readonly PdfRectangle[] Sizes = [new(72, 600, 88, 616), new(112, 600, 128, 616), new(152, 600, 168, 616)];

    internal static PdfFieldDefinition[] Kinds =>
    [
        new() { Name = "size", Type = PdfFieldType.RadioButton, Page = 1, Options = ["S", "M", "L"], Buttons = Sizes, Value = "M" },
        new() { Name = "code", Type = PdfFieldType.Text, Page = 1, Bounds = Code, MaxLength = 6, Comb = true, Value = "AB12" },
        new() { Name = "pin", Type = PdfFieldType.Text, Page = 1, Bounds = Pin, Password = true, Value = "4321" },
        new() { Name = "note", Type = PdfFieldType.Text, Page = 1, Bounds = Note, Multiline = true, RichText = true, Value = "First\nSecond & more" },
    ];

    [Fact]
    public void Added_kinds_read_back_here_and_in_pdfpig()
    {
        var document = Open(Sheets(1));
        Done(document.AddFields(Kinds));

        var fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.Equal((PdfFieldType.RadioButton, "M"), (fields["size"].Type, fields["size"].Value));
        Assert.Equal(["S", "M", "L"], fields["size"].Options);
        Assert.Equal(Sizes[0], fields["size"].Bounds);
        Assert.Equal((true, 6, "AB12"), (fields["code"].Comb, fields["code"].MaxLength, fields["code"].Value));
        Assert.Equal((true, "4321"), (fields["pin"].Password, fields["pin"].Value));
        Assert.True(fields["note"].RichText);
        Assert.Equal("First\nSecond & more", fields["note"].Value);
        Assert.Contains("<p>Second &amp; more</p>", fields["note"].RichValue);

        Done(document.FillFields(new Dictionary<string, string?> { ["size"] = "L", ["code"] = "XY7890", ["pin"] = "0000", ["note"] = "Third" }));
        fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.Equal(["L", "XY7890", "0000", "Third"], new[] { "size", "code", "pin", "note" }.Select(n => fields[n].Value));
        Assert.Contains("<p>Third</p>", fields["note"].RichValue);

        using var pig = UglyToad.PdfPig.PdfDocument.Open(Ok(document.SaveIncremental()));
        Assert.True(pig.TryGetForm(out var form));
        var byName = form.Fields.ToDictionary(f => f.Information.PartialName ?? "");
        var radios = Assert.IsType<AcroRadioButtonsField>(byName["size"]);
        Assert.Equal([false, false, true], radios.Children.Select(c => ((AcroRadioButtonField)c).IsSelected));
        var code = Assert.IsType<AcroTextField>(byName["code"]);
        Assert.Equal(("XY7890", 6), (code.Value, code.MaxLength));
        Assert.True(code.Flags.HasFlag(AcroTextFieldFlags.Comb));
        Assert.True(Assert.IsType<AcroTextField>(byName["pin"]).Flags.HasFlag(AcroTextFieldFlags.Password));
        Assert.True(Assert.IsType<AcroTextField>(byName["note"]).IsRichText);
    }

    [Fact]
    public void A_comb_draws_a_character_in_each_cell_a_password_asterisks_and_a_radio_group_its_button()
    {
        var document = Open(Sheets(1));
        Done(document.AddFields(Kinds));
        Done(document.FillFields(new Dictionary<string, string?> { ["code"] = "XY7890" }));

        using var drawn = Ok(document.RenderPage(1, new PdfPageRenderOptions { Annotations = true }));
        foreach (var box in new[] { Code, Pin, Note, Sizes[1] })
            Assert.True(Inked(drawn, box) > 10, $"nothing is drawn in {box}");
        Assert.Equal(0, Inked(drawn, Inner(Sizes[0])));
        Assert.True(Inked(drawn, Inner(Sizes[1])) > 10, "the button that is on shows no dot");

        Ok(document.FlattenFields());
        var saved = Ok(document.SaveIncremental());
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
        var letters = pig.GetPage(1).Letters.Where(l => l.BoundingBox.Bottom >= Code.Bottom && l.BoundingBox.Top <= Code.Top && l.BoundingBox.Left < Code.Right).ToList();
        Assert.Equal("XY7890", string.Concat(letters.Select(l => l.Value)));
        var cell = Code.Width / 6;
        for (var i = 0; i < 6; i++)
        {
            var centre = (letters[i].BoundingBox.Left + letters[i].BoundingBox.Right) / 2;
            Assert.InRange(centre, Code.Left + cell * i + cell * 0.3, Code.Left + cell * (i + 1) - cell * 0.3);
        }

        var words = Words(saved);
        AssertIn(words, "****", Pin);
        Assert.DoesNotContain(words, w => w.Text.Contains("4321", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("code", "TOOLONG")]
    [InlineData("size", "XL")]
    public void A_value_the_field_cannot_hold_fails_the_fill(string name, string value)
    {
        var document = Open(Sheets(1));
        Done(document.AddFields(Kinds));

        var filled = document.FillFields(new Dictionary<string, string?> { [name] = value });

        Assert.True(filled.TryGetError1(out var error));
        Assert.Equal((PdfFieldFailure.ValueNotAllowed, name), (error.Failure, error.Field));
    }

    [Fact]
    public void Another_producer_s_comb_password_and_rich_text_fields_are_read_and_filled()
    {
        var document = Open(ReaderTests.Bytes("form-formats-pymupdf.pdf"));
        var fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.Equal((true, 6), (fields["code"].Comb, fields["code"].MaxLength));
        Assert.True(fields["pin"].Password);
        Assert.True(fields["note"].RichText);
        Assert.Contains("<b>note</b>", fields["note"].RichValue);

        Done(document.FillFields(new Dictionary<string, string?> { ["code"] = "QW", ["pin"] = "77", ["note"] = "Now plain" }));
        fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.DoesNotContain("<b>", fields["note"].RichValue);
        Assert.Contains("Now plain", fields["note"].RichValue);
        Ok(document.FlattenFields());
        var words = Words(Ok(document.SaveIncremental()));
        AssertIn(words, "**", fields["pin"].Bounds!.Value);
        AssertIn(words, "Now plain", fields["note"].Bounds!.Value);
    }

    [Fact]
    public void Radio_definitions_a_caller_got_wrong_are_programmer_errors()
    {
        var document = Open(Sheets(1));
        var radio = Kinds[0];

        Assert.Throws<ArgumentException>(() => document.AddFields([radio with { Buttons = Sizes[..2] }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([radio with { Options = ["S"], Buttons = Sizes[..1] }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([radio with { Options = ["S", "S", "L"] }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([radio with { Value = "XL" }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([radio with { Bounds = Code }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Kinds[1] with { MaxLength = 0 }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Kinds[1] with { Multiline = true }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Kinds[2] with { Multiline = true }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Kinds[1] with { Value = "TOOLONG" }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Kinds[1] with { Type = PdfFieldType.ComboBox, Options = ["a"], Value = "a" }]));
    }

    private static PdfRectangle Inner(PdfRectangle box) => new(box.Left + 3, box.Bottom + 3, box.Right - 3, box.Top - 3);

    // The pixels of the box darker than mid grey, the page rendered at 72 dpi.
    private static int Inked(PixelBuffer image, PdfRectangle box)
    {
        var count = 0;
        for (var y = (int)(image.Height - box.Top); y < (int)(image.Height - box.Bottom); y++)
            for (var x = (int)box.Left; x < (int)box.Right; x++)
                count += image.Row(y)[x * 4 + 1] < 128 ? 1 : 0;
        return count;
    }
}
