using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Result;
using UglyToad.PdfPig.AcroForms.Fields;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Forms;

/// <summary>
///     Formatted fields, validation, calculation order and actions, on a form PyMuPDF wrote with the scripts of Acrobat's AForm
///     library (<c>Fixtures/make-form-fixtures.py</c>): the formats are recognised from the script's text, the value is kept as
///     given and drawn as the format shows it, a value the format or the range refuses fails the fill, the caller's calculator
///     runs in the form's order, and the actions come through a fill and an incremental save unchanged.
/// </summary>
public class FieldFormatTests
{
    private static byte[] Formats => ReaderTests.Bytes("form-formats-pymupdf.pdf");

    [Fact]
    public void The_formats_validation_and_calculation_order_are_read_from_the_scripts()
    {
        var fields = Ok(Open(Formats).ReadFields()).ToDictionary(f => f.Name);

        Assert.Equal(new PdfFieldFormat
        {
            Kind = PdfFieldFormatKind.Number, Decimals = 2, Separators = PdfNumberSeparators.CommaAndDot, Negative = PdfNegativeStyle.MinusSign,
            Currency = "€ ", CurrencyFirst = true, Script = "AFNumber_Format(2, 0, 0, 0, \"€ \", true);",
        }, fields["amount"].Format);
        Assert.Equal((PdfNumberSeparators.DotAndComma, PdfNegativeStyle.Parentheses, ""), (fields["extra"].Format!.Separators, fields["extra"].Format!.Negative, fields["extra"].Format!.Currency));
        Assert.Equal((PdfFieldFormatKind.Percent, 1), (fields["rate"].Format!.Kind, fields["rate"].Format!.Decimals));
        Assert.Equal((PdfFieldFormatKind.Date, "dd/mm/yyyy"), (fields["due"].Format!.Kind, fields["due"].Format!.DatePattern));
        Assert.Null(fields["quantity"].Format);
        Assert.Equal((0d, 100d), (fields["quantity"].Minimum, fields["quantity"].Maximum));
        Assert.Null(fields["amount"].Minimum);

        Assert.Equal(0, fields["total"].CalculationOrder);
        Assert.All(fields.Values.Where(f => f.Name != "total"), f => Assert.Null(f.CalculationOrder));

        // The value is what the field holds, not what its format shows.
        Assert.Equal("1234.5", fields["amount"].Value);
        Assert.Equal("2026-03-05", fields["due"].Value);
    }

    [Fact]
    public void A_formatted_value_is_kept_as_given_and_drawn_as_the_format_shows_it()
    {
        var document = Open(Formats);
        Done(document.FillFields(new Dictionary<string, string?>
        {
            ["amount"] = "1234.5", ["extra"] = "-20", ["rate"] = "0.125", ["due"] = "2026-03-05", ["quantity"] = "42",
        }));

        var fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.Equal(["1234.5", "-20", "0.125", "2026-03-05", "42"], new[] { "amount", "extra", "rate", "due", "quantity" }.Select(n => fields[n].Value));

        // PdfPig reads the values the file holds.
        var saved = Ok(document.SaveIncremental());
        using (var pig = UglyToad.PdfPig.PdfDocument.Open(saved))
        {
            Assert.True(pig.TryGetForm(out var form));
            var byName = form.Fields.ToDictionary(f => f.Information.PartialName ?? "");
            Assert.Equal("1234.5", Assert.IsType<AcroTextField>(byName["amount"]).Value);
            Assert.Equal("2026-03-05", Assert.IsType<AcroTextField>(byName["due"]).Value);
        }

        // The appearances show the formatted text, each in its own field's box.
        Ok(document.FlattenFields());
        var text = Words(Ok(document.SaveIncremental()));
        AssertIn(text, "€ 1,234.50", fields["amount"].Bounds!.Value);
        AssertIn(text, "(20,00)", fields["extra"].Bounds!.Value);
        AssertIn(text, "12.5%", fields["rate"].Bounds!.Value);
        AssertIn(text, "05/03/2026", fields["due"].Bounds!.Value);
        Assert.DoesNotContain(text, w => w.Text is "1234.5" or "-20" or "0.125" or "2026-03-05");
    }

    [Theory]
    [InlineData("amount", "12 euros")]
    [InlineData("rate", "half")]
    [InlineData("due", "2026-02-30")]
    [InlineData("due", "tomorrow")]
    [InlineData("quantity", "101")]
    [InlineData("quantity", "-1")]
    public void A_value_the_format_cannot_read_or_the_range_refuses_fails_the_fill_and_changes_nothing(string name, string value)
    {
        var document = Open(Formats);

        var filled = document.FillFields(new Dictionary<string, string?> { ["note"] = "changed", [name] = value });

        Assert.True(filled.TryGetError1(out var error), "the value was taken");
        Assert.Equal((PdfFieldFailure.ValueNotAllowed, name), (error.Failure, error.Field));
        Assert.Equal(Formats, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void Values_in_the_field_s_own_notation_are_taken()
    {
        var document = Open(Formats);
        Done(document.FillFields(new Dictionary<string, string?> { ["extra"] = "1234,5", ["due"] = "31/12/2026", ["quantity"] = "100" }));

        var fields = Ok(document.ReadFields()).ToDictionary(f => f.Name);
        Assert.Equal(("1234,5", "31/12/2026"), (fields["extra"].Value, fields["due"].Value));
        Ok(document.FlattenFields());
        var text = Words(Ok(document.SaveIncremental()));
        AssertIn(text, "1.234,50", fields["extra"].Bounds!.Value);
        AssertIn(text, "31/12/2026", fields["due"].Bounds!.Value);
    }

    [Fact]
    public void The_calculator_recomputes_the_calculated_fields_after_the_fill_in_the_form_s_order()
    {
        var document = Open(Formats);
        var calls = new List<(string Name, string? Amount, string? Script)>();

        Done(document.FillFields(new Dictionary<string, string?> { ["amount"] = "100" }, calculate: (field, values) =>
        {
            calls.Add((field.Name, values["amount"], field.Actions.Single(a => a.Trigger == PdfFieldTrigger.Calculate).Script));
            return (double.Parse(values["amount"]!, System.Globalization.CultureInfo.InvariantCulture)
                    + double.Parse(values["extra"]!, System.Globalization.CultureInfo.InvariantCulture)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }));

        Assert.Equal([("total", "100", "AFSimple_Calculate(\"SUM\", new Array (\"amount\", \"extra\"));")], calls);
        var total = Ok(document.ReadFields()).Single(f => f.Name == "total");
        Assert.Equal("80", total.Value);
        Ok(document.FlattenFields());
        AssertIn(Words(Ok(document.SaveIncremental())), "€ 80.00", total.Bounds!.Value);
    }

    [Fact]
    public void Without_a_calculator_the_calculated_fields_stay_as_they_were()
    {
        var document = Open(Formats);
        Done(document.FillFields(new Dictionary<string, string?> { ["amount"] = "100" }));

        Assert.Null(Ok(document.ReadFields()).Single(f => f.Name == "total").Value);
    }

    [Fact]
    public void A_calculated_value_the_field_cannot_take_fails_the_fill_and_changes_nothing()
    {
        var document = Open(Formats);

        var filled = document.FillFields(new Dictionary<string, string?> { ["amount"] = "100" }, calculate: (_, _) => "not a number");

        Assert.True(filled.TryGetError1(out var error));
        Assert.Equal((PdfFieldFailure.ValueNotAllowed, "total"), (error.Failure, error.Field));
        Assert.Equal(Formats, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void The_actions_are_listed_and_come_through_a_fill_and_an_incremental_save_unchanged()
    {
        var before = Ok(Open(Formats).ReadFields()).ToDictionary(f => f.Name, f => f.Actions);

        Assert.Equal(
        [
            new PdfFieldAction { Trigger = PdfFieldTrigger.Keystroke, Kind = "JavaScript", Script = "AFNumber_Keystroke(2, 0, 0, 0, \"€ \", true);" },
            new PdfFieldAction { Trigger = PdfFieldTrigger.Format, Kind = "JavaScript", Script = "AFNumber_Format(2, 0, 0, 0, \"€ \", true);" },
        ], before["amount"]);
        Assert.Equal([new PdfFieldAction { Trigger = PdfFieldTrigger.Validate, Kind = "JavaScript", Script = "AFRange_Validate(true, 0, true, 100);" }], before["quantity"]);
        Assert.Equal([new PdfFieldAction { Trigger = PdfFieldTrigger.Activate, Kind = "JavaScript", Script = "app.alert(\"Hello\");" }], before["hello"]);
        Assert.Equal([new PdfFieldAction { Trigger = PdfFieldTrigger.Activate, Kind = "ResetForm" }], before["clear"]);
        Assert.Empty(before["code"]);

        var document = Open(Formats);
        Done(document.FillFields(new Dictionary<string, string?> { ["amount"] = "5", ["quantity"] = "3", ["code"] = "X" }));
        var after = Ok(Open(Ok(document.SaveIncremental())).ReadFields()).ToDictionary(f => f.Name, f => f.Actions);

        Assert.Equal(before.Keys, after.Keys);
        Assert.All(before, pair => Assert.Equal(pair.Value, after[pair.Key]));
    }

    [Fact]
    public void A_radio_group_with_export_values_reads_and_fills_by_export_value_or_state()
    {
        var document = Open(Formats);
        var payment = Ok(document.ReadFields()).Single(f => f.Name == "payment");
        Assert.Equal((PdfFieldType.RadioButton, "cash"), (payment.Type, payment.Value));
        Assert.Equal(["card", "cash", "transfer"], payment.Options);

        Done(document.FillFields(new Dictionary<string, string?> { ["payment"] = "transfer" }));
        Assert.Equal("transfer", Ok(document.ReadFields()).Single(f => f.Name == "payment").Value);
        Done(document.FillFields(new Dictionary<string, string?> { ["payment"] = "0" }));
        Assert.Equal("card", Ok(document.ReadFields()).Single(f => f.Name == "payment").Value);

        using var pig = UglyToad.PdfPig.PdfDocument.Open(Ok(document.SaveIncremental()));
        Assert.True(pig.TryGetForm(out var form));
        var radios = Assert.IsType<AcroRadioButtonsField>(form.Fields.Single(f => f.Information.PartialName == "payment"));
        Assert.Equal([true, false, false], radios.Children.Select(c => ((AcroRadioButtonField)c).IsSelected));
    }

    internal static List<UglyToad.PdfPig.Content.Word> Words(byte[] pdf)
    {
        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return [.. pig.GetPage(1).GetWords()];
    }

    /// <summary>The words of <paramref name="text" />, in a row inside <paramref name="box" />, make <paramref name="expected" />.</summary>
    internal static void AssertIn(List<UglyToad.PdfPig.Content.Word> text, string expected, PdfRectangle box)
    {
        var inside = text.Where(w => w.BoundingBox.Left >= box.Left - 1 && w.BoundingBox.Right <= box.Right + 1
                                     && w.BoundingBox.Bottom >= box.Bottom - 1 && w.BoundingBox.Top <= box.Top + 1)
            .OrderBy(w => w.BoundingBox.Left).Select(w => w.Text);
        Assert.Equal(expected, string.Join(' ', inside));
    }

    internal static void Done(VoidResult<PdfFieldError, PdfReadError> result)
    {
        Assert.False(result.TryGetError1(out var field), field?.Reason);
        Assert.False(result.TryGetError2(out var read), read?.Reason);
    }
}
