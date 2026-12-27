using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Tests.Opening;
using Pragmatic.Pdf.Tests.Reading;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Forms;

/// <summary>
///     Forms a hostile file can build: a field tree that names a field among its own kids, twice, so walking it naively doubles
///     at every level; and mutations of a real form, each read, filled, flattened and saved through the public API with a
///     typed error or a result, never an exception or a hang.
/// </summary>
public class HostileFormTests
{
    [Fact]
    public async Task A_field_that_names_itself_among_its_kids_is_read_once()
    {
        var pdf = TestFiles.Write(document: writer =>
        {
            var field = writer.File.Allocate();
            var widget = writer.File.Write(new PdfDictionary().Set("Type", "Annot").Set("Subtype", "Widget")
                .Set("Rect", PdfArray.OfNumbers(10, 10, 100, 30)).Set("Parent", field));
            // Twice itself, then its widget: walked as a tree, 2^depth visits.
            writer.File.Write(field, new PdfDictionary().SetText("T", "loop").Set("FT", "Tx")
                .Set("Kids", new PdfArray().Add(field).Add(field).Add(widget)));
            writer.Catalog.Set("AcroForm", new PdfDictionary().Set("Fields", new PdfArray().Add(field)));
        });

        // Waited on, not awaited to the end: walked as a tree, the read would not end.
        var document = Open(pdf);
        var read = Task.Run(() => document.ReadFields());
        Assert.True(ReferenceEquals(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5)))), "the read did not end");
        Assert.Single(Ok(await read));
    }

    [Fact]
    public async Task Mutated_forms_are_read_filled_flattened_and_saved_or_refused_with_a_typed_error()
    {
        var original = ReaderTests.Bytes("form-pymupdf.pdf");
        var random = new Random(20261227);
        var withFields = 0;
        for (var round = 0; round < 200; round++)
        {
            var mutated = HostileFileTests.Mutate(original, round, random);
            var task = Task.Run(() => ReadFillFlattenSave(mutated));
            var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.True(ReferenceEquals(finished, task), $"round {round} ({round % 4}) hung");
            if (await task)
                withFields++;
        }

        Assert.True(withFields > 0, "no mutated form gave its fields: the operations were never reached");
    }

    /// <summary>Every form operation through the public API, which returns a result or a typed error: an exception fails the round.</summary>
    private static bool ReadFillFlattenSave(byte[] mutated)
    {
        var opened = PdfDocument.Open(mutated);
        if (opened.IsFailure)
            return false;
        var document = opened.Value;
        if (!document.ReadFields().TryGetValue(out var fields) || fields.Count == 0)
            return false;

        var values = new Dictionary<string, string?>();
        foreach (var field in fields)
            values.TryAdd(field.Name, field.Type is PdfFieldType.CheckBox or PdfFieldType.RadioButton ? "Off" : "Filled");
        _ = document.FillFields(values);
        _ = document.FlattenFields();
        if (document.CanSaveIncrementally)
            _ = document.SaveIncremental();
        else
            _ = document.Save();
        return true;
    }
}
