using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Tests.Reading;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Editing;

/// <summary>
///     Pages arranged, duplicated, deleted, inserted from another document, turned and cropped, then saved both ways: each
///     result read back by PdfPig, an independent reader, and an incremental save checked to begin with the original bytes.
/// </summary>
public class PageEditTests
{
    [Fact]
    public void Pages_are_reordered_duplicated_and_deleted_and_both_saves_agree()
    {
        var five = Sheets(5);
        var document = Open(five);
        document.ArrangePages([5, 3, 1, 3]);
        Assert.Equal(4, document.PageCount);

        var incremental = Ok(document.SaveIncremental());
        Assert.True(incremental.AsSpan().StartsWith(five), "an incremental save keeps the original bytes");
        Assert.Equal(["Sheet 5 of A", "Sheet 3 of A", "Sheet 1 of A", "Sheet 3 of A"], PageTexts(incremental));
        var rewritten = Ok(document.Save());
        Assert.Equal(PageTexts(incremental), PageTexts(rewritten));

        // Further edits work on the pages as they are now.
        document.DeletePages([1, 4]);
        document.DuplicatePage(2);
        Assert.Equal(["Sheet 3 of A", "Sheet 1 of A", "Sheet 1 of A"], PageTexts(Ok(document.SaveIncremental())));
    }

    [Fact]
    public void A_page_tree_of_several_levels_is_rearranged_with_what_its_pages_inherited()
    {
        // Pages that hold only their content: font, media box and turn come from the nodes above them.
        var nested = NestedSheets();
        var document = Open(nested);
        Assert.Equal([(90, 300.0), (90, 300.0), (0, 500.0), (0, 500.0)], document.Pages.Select(p => (p.Rotation, p.MediaBox.Width)));
        document.ArrangePages([4, 1, 3]);

        // Out of their nodes, the pages keep what they inherited, read back by PdfPig from both saves.
        foreach (var saved in new[] { Ok(document.SaveIncremental()), Ok(document.Save()) })
        {
            using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
            Assert.Equal(["Sheet 4 of N", "Sheet 1 of N", "Sheet 3 of N"], pig.GetPages().Select(p => p.Text.Trim()));
            Assert.Equal([0, 90, 0], pig.GetPages().Select(p => p.Rotation.Value));
            Assert.Equal([500.0, 300.0, 500.0], pig.GetPages().Select(p => p.MediaBox.Bounds.Width));
        }
    }

    [Fact]
    public void Wrong_page_numbers_and_an_empty_document_are_refused()
    {
        var document = Open(Sheets(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.ArrangePages([4]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.DeletePages([0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.DuplicatePage(4));
        Assert.Throws<ArgumentException>(() => document.ArrangePages([]));
        Assert.Throws<ArgumentException>(() => document.DeletePages([1, 2, 3]));
        Assert.Equal(3, document.PageCount); // nothing refused changed anything
    }

    [Fact]
    public void Pages_of_another_document_are_inserted_and_the_result_is_saved_by_rewriting()
    {
        var a = Open(Sheets(3));
        var b = Open(Sheets(2, "B"));
        a.RotatePages(90, [3]); // an edit made before the insert is part of the result
        Ok(a.InsertPages(2, b));
        Assert.Equal(5, a.PageCount);
        Assert.False(a.CanSaveIncrementally);
        Assert.Throws<InvalidOperationException>(() => a.SaveIncremental());

        var saved = Ok(a.Save());
        Assert.Equal(["Sheet 1 of A", "Sheet 1 of B", "Sheet 2 of B", "Sheet 2 of A", "Sheet 3 of A"], PageTexts(saved));
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
        Assert.Equal(90, pig.GetPage(5).Rotation.Value);

        var c = Open(Sheets(3));
        Ok(c.InsertPages(4, Open(Sheets(2, "B")), [2]));
        Assert.Equal(["Sheet 1 of A", "Sheet 2 of A", "Sheet 3 of A", "Sheet 2 of B"], PageTexts(Ok(c.Save())));
        Assert.Throws<ArgumentOutOfRangeException>(() => c.InsertPages(6, b));
        Assert.Throws<ArgumentOutOfRangeException>(() => c.InsertPages(1, b, [3]));
        Assert.Throws<ArgumentException>(() => c.InsertPages(1, c));
    }

    [Fact]
    public void A_turn_adds_to_the_page_s_own_and_a_crop_sets_the_region_shown()
    {
        var three = Sheets(3);
        var document = Open(three);
        document.RotatePages(90, [2]);
        document.RotatePages(270);
        document.RotatePages(-180, [3]);
        Assert.Equal([270, 0, 90], document.Pages.Select(p => p.Rotation));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RotatePages(45));

        document.CropPages(new PdfRectangle(50, 100, 545, 742), [1]);
        Assert.Equal(new PdfRectangle(50, 100, 545, 742), document.Pages[0].CropBox);
        Assert.Equal(595, document.Pages[0].MediaBox.Width);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.CropPages(new PdfRectangle(10, 10, 10, 50)));

        var saved = Ok(document.SaveIncremental());
        Assert.True(saved.AsSpan().StartsWith(three));
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
        Assert.Equal([270, 0, 90], pig.GetPages().Select(p => p.Rotation.Value));
        var crop = pig.GetPage(1).CropBox.Bounds;
        Assert.Equal((50.0, 100.0, 545.0, 742.0), (crop.Left, crop.Bottom, crop.Right, crop.Top));
        Assert.Equal(595, pig.GetPage(2).CropBox.Bounds.Width, 3); // untouched
        Assert.Equal("Sheet 1 of A", pig.GetPage(1).Text.Trim());

        // Opened again, the document reads what was saved.
        Assert.Equal([270, 0, 90], Open(saved).Pages.Select(p => p.Rotation));
    }

    [Fact]
    public void An_encrypted_file_stays_encrypted_saved_incrementally_and_is_rewritten_only_when_asked()
    {
        var encrypted = ReaderTests.Bytes("sample-aes-256-user.pdf");
        var document = Open(encrypted, "secret");
        document.RotatePages(90, [1]);

        var incremental = Ok(document.SaveIncremental());
        Assert.True(incremental.AsSpan().StartsWith(encrypted));
        Assert.Equal(PdfOpenFailure.PasswordRequired, PdfDocument.Open(incremental).Error.Failure);
        Assert.Equal(90, Open(incremental, "secret").Pages[0].Rotation);

        Assert.Throws<InvalidOperationException>(() => document.Save());
        var plain = Ok(document.Save(new PdfSaveOptions { RemoveEncryption = true }));
        var reopened = Open(plain);
        Assert.False(reopened.IsEncrypted);
        Assert.Equal(90, reopened.Pages[0].Rotation);
        using var pig = UglyToad.PdfPig.PdfDocument.Open(plain);
        using var source = UglyToad.PdfPig.PdfDocument.Open(encrypted, new UglyToad.PdfPig.ParsingOptions { Password = "secret" });
        Assert.Equal(source.GetPage(1).Text, pig.GetPage(1).Text);
    }

    [Fact]
    public void A_repaired_file_is_edited_and_saved_by_rewriting_only()
    {
        var damaged = ReaderTests.Bytes("sample-shifted.pdf");
        var document = Open(damaged);
        Assert.True(document.WasRepaired);
        Assert.False(document.CanSaveIncrementally);
        document.RotatePages(180);
        Ok(document.Stamp([new PdfStamp { Text = "Repaired copy" }]));
        Assert.Throws<InvalidOperationException>(() => document.SaveIncremental());

        var saved = Ok(document.Save());
        var reopened = Open(saved);
        Assert.False(reopened.WasRepaired);
        Assert.All(reopened.Pages, p => Assert.Equal(180, p.Rotation));
        Assert.Contains("Repaired copy", PageTexts(saved)[0], StringComparison.Ordinal);
    }
}
