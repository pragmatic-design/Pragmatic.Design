using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Result;
using UglyToad.PdfPig.AcroForms.Fields;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Forms;

/// <summary>
///     Interactive forms: another producer's fields read, filled with new appearances, flattened into page content; fields added
///     to a document that had no form. PdfPig reads every result back as the independent reader: the values from the form,
///     the drawn appearances from the page once flattened.
/// </summary>
public class FormTests
{
    private static byte[] PyMuPdfForm => ReaderTests.Bytes("form-pymupdf.pdf");

    [Fact]
    public void The_fields_of_another_producers_form_are_read_with_their_values()
    {
        var fields = Ok(Open(PyMuPdfForm).ReadFields());

        Assert.Equal(["name", "notes", "agree", "country", "newsletter"], fields.Select(f => f.Name));
        Assert.Equal([PdfFieldType.Text, PdfFieldType.Text, PdfFieldType.CheckBox, PdfFieldType.ComboBox, PdfFieldType.CheckBox], fields.Select(f => f.Type));
        Assert.Equal("Ada Lovelace", fields[0].Value);
        Assert.True(fields[1].Multiline);
        Assert.False(fields[0].Multiline);
        Assert.Equal(["Italy", "France", "Spain"], fields[3].Options);
        Assert.Equal("Italy", fields[3].Value);
        Assert.Null(fields[4].Value);
        Assert.All(fields, f => Assert.Equal(1, f.Page));

        // The same values and boxes as PdfPig finds.
        using var pig = UglyToad.PdfPig.PdfDocument.Open(PyMuPdfForm);
        Assert.True(pig.TryGetForm(out var form));
        var byName = form.Fields.ToDictionary(f => f.Information.PartialName ?? "");
        Assert.Equal(Assert.IsType<AcroTextField>(byName["name"]).Value, fields[0].Value);
        Assert.Equal(Assert.IsType<AcroCheckboxField>(byName["agree"]).IsChecked, fields[2].Value is not null);
        Assert.Equal(Assert.IsType<AcroComboBoxField>(byName["country"]).SelectedOptions.Single(), fields[3].Value);
        var box = byName["name"].Bounds!.Value;
        Assert.Equal(new PdfRectangle(box.Left, box.Bottom, box.Right, box.Top), fields[0].Bounds);
    }

    [Fact]
    public void Filled_fields_read_back_the_same_here_and_in_pdfpig_after_the_original_bytes()
    {
        var document = Open(PyMuPdfForm);
        Done(document.FillFields(new Dictionary<string, string?>
        {
            ["name"] = "Grace Hopper",
            ["notes"] = "one\ntwo\nthree",
            ["agree"] = "Off",
            ["newsletter"] = "Yes",
            ["country"] = "Spain",
        }));

        var fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.Equal("Grace Hopper", fields["name"].Value);
        Assert.Equal("one\ntwo\nthree", fields["notes"].Value);
        Assert.Null(fields["agree"].Value);
        Assert.Equal(fields["newsletter"].Options[0], fields["newsletter"].Value);
        Assert.Equal("Spain", fields["country"].Value);

        var filled = Ok(document.SaveIncremental());
        Assert.True(filled.AsSpan().StartsWith(PyMuPdfForm));
        using var pig = UglyToad.PdfPig.PdfDocument.Open(filled);
        Assert.True(pig.TryGetForm(out var form));
        var byName = form.Fields.ToDictionary(f => f.Information.PartialName ?? "");
        Assert.Equal("Grace Hopper", Assert.IsType<AcroTextField>(byName["name"]).Value);
        Assert.Equal("Spain", Assert.IsType<AcroComboBoxField>(byName["country"]).SelectedOptions.Single());
        Assert.True(Assert.IsType<AcroCheckboxField>(byName["newsletter"]).IsChecked);
        Assert.False(Assert.IsType<AcroCheckboxField>(byName["agree"]).IsChecked);
    }

    [Fact]
    public void Filled_values_are_drawn_where_the_fields_are_as_flattening_shows()
    {
        var document = Open(PyMuPdfForm);
        Done(document.FillFields(new Dictionary<string, string?> { ["name"] = "Flat Name", ["country"] = "France", ["notes"] = "First line\nSecond line" }));
        var name = Ok(document.ReadFields()).Single(f => f.Name == "name").Bounds!.Value;
        Ok(document.FlattenFields());

        Assert.Empty(Ok(document.ReadFields()));
        Assert.DoesNotContain(Ok(document.ReadAnnotations()), a => a.Subtype == "Widget");
        using var pig = UglyToad.PdfPig.PdfDocument.Open(Ok(document.SaveIncremental()));
        Assert.False(pig.TryGetForm(out _), "the form is still there");
        var page = pig.GetPage(1);
        Assert.Empty(page.GetAnnotations());
        var words = page.GetWords().ToList();
        Assert.Contains(words, w => w.Text == "France");
        Assert.Contains(words, w => w.Text == "Application"); // the page's own content stays

        // The value sits inside the field's box, and the two lines of the notes on two baselines, the first above.
        var flat = words.Single(w => w.Text == "Flat").BoundingBox;
        Assert.InRange(flat.Left, name.Left, name.Right);
        Assert.InRange(flat.Bottom, name.Bottom, name.Top);
        var first = words.Single(w => w.Text == "First").BoundingBox.Bottom;
        var second = words.Single(w => w.Text == "Second").BoundingBox.Bottom;
        Assert.True(first > second + 5, $"first line at {first}, second at {second}");
    }

    [Fact]
    public void A_field_that_cannot_take_its_value_fails_the_fill_and_changes_nothing()
    {
        var document = Open(PyMuPdfForm);

        AssertField(PdfFieldFailure.NotFound, "nobody", document.FillFields(new Dictionary<string, string?> { ["name"] = "Changed", ["nobody"] = "x" }));
        AssertField(PdfFieldFailure.ValueNotAllowed, "agree", document.FillFields(new Dictionary<string, string?> { ["agree"] = "Maybe" }));

        Assert.Equal("Ada Lovelace", Ok(document.ReadFields())[0].Value);
        Assert.Equal(PyMuPdfForm, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void Fields_added_to_a_document_without_a_form_are_read_filled_and_seen_by_pdfpig()
    {
        var sheet = Sheets(2);
        var document = Open(sheet);
        Assert.Empty(Ok(document.ReadFields()));
        Done(document.AddFields(
        [
            new PdfFieldDefinition { Name = "customer", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 680, 300, 704), Value = "Initial", Tooltip = "Customer name" },
            new PdfFieldDefinition { Name = "remarks", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 560, 400, 660), Multiline = true, FontSize = 10 },
            new PdfFieldDefinition { Name = "vat", Type = PdfFieldType.CheckBox, Page = 1, Bounds = new PdfRectangle(72, 520, 88, 536), Value = "Yes" },
            new PdfFieldDefinition { Name = "tier", Type = PdfFieldType.ComboBox, Page = 2, Bounds = new PdfRectangle(72, 480, 200, 504), Options = ["Basic", "Pro"], Value = "Pro" },
            new PdfFieldDefinition { Name = "colours", Type = PdfFieldType.ListBox, Page = 2, Bounds = new PdfRectangle(72, 400, 200, 470), Options = ["Red", "Green"] },
            new PdfFieldDefinition { Name = "send", Type = PdfFieldType.PushButton, Page = 2, Bounds = new PdfRectangle(300, 480, 380, 504) },
            new PdfFieldDefinition { Name = "signature", Type = PdfFieldType.Signature, Page = 2, Bounds = new PdfRectangle(300, 100, 500, 160) },
        ]));

        var fields = Ok(document.ReadFields());
        Assert.Equal(["customer", "remarks", "vat", "tier", "colours", "send", "signature"], fields.Select(f => f.Name));
        Assert.Equal([PdfFieldType.Text, PdfFieldType.Text, PdfFieldType.CheckBox, PdfFieldType.ComboBox, PdfFieldType.ListBox, PdfFieldType.PushButton, PdfFieldType.Signature], fields.Select(f => f.Type));
        Assert.Equal(["Initial", null, "Yes", "Pro", null, null, null], fields.Select(f => f.Value));
        Assert.Equal([1, 1, 1, 2, 2, 2, 2], fields.Select(f => f.Page));
        Assert.True(fields[1].Multiline);
        Assert.Equal(new PdfRectangle(300, 100, 500, 160), fields[6].Bounds);

        Done(document.FillFields(new Dictionary<string, string?> { ["customer"] = "ACME S.p.A.", ["vat"] = "Off", ["colours"] = "Green" }));
        var saved = Ok(document.SaveIncremental());
        Assert.True(saved.AsSpan().StartsWith(sheet));
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
        Assert.True(pig.TryGetForm(out var form));
        var byName = form.Fields.ToDictionary(f => f.Information.PartialName ?? "");
        Assert.Equal(7, byName.Count);
        Assert.Equal("ACME S.p.A.", Assert.IsType<AcroTextField>(byName["customer"]).Value);
        Assert.False(Assert.IsType<AcroCheckboxField>(byName["vat"]).IsChecked);
        Assert.Equal("Pro", Assert.IsType<AcroComboBoxField>(byName["tier"]).SelectedOptions.Single());
        Assert.IsType<AcroSignatureField>(byName["signature"]);
        Assert.Equal(3, pig.GetPage(1).GetAnnotations().Count());
        Assert.Equal(4, pig.GetPage(2).GetAnnotations().Count());
    }

    [Fact]
    public void A_field_added_under_a_name_the_form_holds_fails_and_adds_nothing()
    {
        var document = Open(PyMuPdfForm);
        var added = document.AddFields(
        [
            new PdfFieldDefinition { Name = "fresh", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(10, 10, 100, 30) },
            new PdfFieldDefinition { Name = "name", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(10, 40, 100, 60) },
        ]);

        AssertField(PdfFieldFailure.AlreadyExists, "name", added);
        Assert.Equal(5, Ok(document.ReadFields()).Count);
        Assert.Equal(PyMuPdfForm, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void Definitions_a_caller_got_wrong_are_programmer_errors()
    {
        var document = Open(Sheets(1));
        PdfFieldDefinition Text(string name, int page = 1) => new() { Name = name, Type = PdfFieldType.Text, Page = page, Bounds = new PdfRectangle(10, 10, 100, 30) };

        Assert.Throws<ArgumentException>(() => document.AddFields([]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Text("a"), Text("a")]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddFields([Text("a", page: 2)]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Text("a") with { Type = PdfFieldType.RadioButton }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Text("a") with { Type = PdfFieldType.ComboBox }]));
        Assert.Throws<ArgumentException>(() => document.AddFields([Text("a") with { Type = PdfFieldType.ListBox, Options = ["x"], Value = "y" }]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddFields([Text("a") with { Bounds = new PdfRectangle(10, 10, 10, 30) }]));
        Assert.Throws<ArgumentNullException>(() => document.FillFields(null!));
    }

    [Fact]
    public void A_push_button_takes_no_value()
    {
        var document = Open(Sheets(1));
        Done(document.AddFields([new PdfFieldDefinition { Name = "send", Type = PdfFieldType.PushButton, Page = 1, Bounds = new PdfRectangle(10, 10, 100, 30) }]));

        AssertField(PdfFieldFailure.TakesNoValue, "send", document.FillFields(new Dictionary<string, string?> { ["send"] = "x" }));
    }

    [Fact]
    public void Flattened_fields_land_in_their_boxes_on_a_page_whose_content_leaves_a_transform_behind()
    {
        // The page's content moves and doubles everything after it and never restores the state.
        var page = Extraction.TextExtractionTests.OnePage(_ => (new Objects.PdfDictionary(), "2 0 0 2 100 100 cm\n"));
        var document = Open(page);
        var box = new PdfRectangle(72, 700, 300, 724);
        Done(document.AddFields([new PdfFieldDefinition { Name = "city", Type = PdfFieldType.Text, Page = 1, Bounds = box, Value = "Turin" }]));
        Ok(document.FlattenFields());

        using var pig = UglyToad.PdfPig.PdfDocument.Open(Ok(document.SaveIncremental()));
        var word = pig.GetPage(1).GetWords().Single(w => w.Text == "Turin").BoundingBox;
        Assert.InRange(word.Left, box.Left, box.Right);
        Assert.InRange(word.Bottom, box.Bottom, box.Top);
    }

    [Fact]
    public void A_form_in_an_encrypted_file_is_added_and_filled_under_its_key()
    {
        var encrypted = ReaderTests.Bytes("sample-aes-256-user.pdf");
        var document = Open(encrypted, "secret");
        Done(document.AddFields([new PdfFieldDefinition { Name = "city", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 72, 300, 96) }]));
        Done(document.FillFields(new Dictionary<string, string?> { ["city"] = "Città di Castello" }));

        var saved = Ok(document.SaveIncremental());
        Assert.True(saved.AsSpan().StartsWith(encrypted));
        Assert.Equal("Città di Castello", Ok(Open(saved, "secret").ReadFields()).Single().Value);
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new UglyToad.PdfPig.ParsingOptions { Password = "secret" });
        Assert.True(pig.TryGetForm(out var form));
        Assert.Equal("Città di Castello", Assert.IsType<AcroTextField>(form.Fields.Single()).Value);
    }

    private static void Done(VoidResult<PdfFieldError, PdfReadError> result)
    {
        Assert.False(result.TryGetError1(out var field), field?.Reason);
        Assert.False(result.TryGetError2(out var read), read?.Reason);
    }

    private static void AssertField(PdfFieldFailure failure, string name, VoidResult<PdfFieldError, PdfReadError> result)
    {
        Assert.True(result.TryGetError1(out var error), "no field error");
        Assert.Equal((failure, name), (error.Failure, error.Field));
    }
}
