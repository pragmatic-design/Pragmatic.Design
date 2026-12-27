using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Archive;

/// <summary>
///     Files embedded in an opened document: added by an incremental update, listed in the name tree and as associated files,
///     read back by the library and by PdfPig; a name already taken replaced; an encrypted file embedding them under its key;
///     a hostile name tree read in bounded time.
/// </summary>
public class AttachmentTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Xml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><invoice><total>12.00</total></invoice>");
    private static readonly byte[] Csv = Encoding.UTF8.GetBytes("item,amount\nwidgets,12\n");

    private static readonly PdfAttachment Invoice = new()
    {
        FileName = "factur-x.xml", Content = Xml, MimeType = "text/xml", Description = "Invoice data", Relationship = PdfAttachmentRelationship.Data,
        Modified = new DateTimeOffset(2026, 12, 26, 8, 30, 0, TimeSpan.FromHours(1)),
    };

    private static readonly PdfAttachment Source = new() { FileName = "source.csv", Content = Csv, MimeType = "text/csv", Relationship = PdfAttachmentRelationship.Source };

    [Fact]
    public void Files_added_are_read_back_by_the_library_and_by_pdfpig_after_an_incremental_save()
    {
        var original = Sheets(2);
        var document = Open(original);
        Ok(document.AddAttachments([Source, Invoice], Noon));
        var saved = Ok(document.SaveIncremental());

        Assert.True(saved.AsSpan().StartsWith(original));
        var read = Ok(Open(saved).ReadAttachments());
        Assert.Equal(["factur-x.xml", "source.csv"], read.Select(a => a.FileName)); // name order, not the order given
        Assert.Equal(Xml, read[0].Content.ToArray());
        Assert.Equal("text/xml", read[0].MimeType);
        Assert.Equal("Invoice data", read[0].Description);
        Assert.Equal(PdfAttachmentRelationship.Data, read[0].Relationship);
        Assert.Equal(Invoice.Modified, read[0].Modified);
        Assert.Equal(PdfAttachmentRelationship.Source, read[1].Relationship);
        Assert.Equal(Noon, read[1].Modified);

        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved);
        Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
        Assert.Equal(2, embedded.Count);
        Assert.Equal(Xml, embedded.Single(f => f.Name == "factur-x.xml").Bytes.ToArray());
        Assert.Equal(Csv, embedded.Single(f => f.Name == "source.csv").Bytes.ToArray());
        Assert.Equal(2, pig.NumberOfPages);
    }

    [Fact]
    public void The_file_carries_the_associated_files_and_the_parameters_the_standard_names()
    {
        var document = Open(Sheets(1));
        Ok(document.AddAttachments([Invoice], Noon));
        var reader = PdfDocumentReader.Open(Ok(document.SaveIncremental()));

        var associated = reader.Get<PdfArray>(reader.Catalog, "AF");
        Assert.Equal(1, associated?.Count);
        var specification = Assert.IsType<PdfDictionary>(reader.Resolve(associated![0]));
        Assert.Equal("Data", reader.Get<PdfName>(specification, "AFRelationship")?.Value);
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Get<PdfDictionary>(specification, "EF")!["F"]));
        Assert.Equal("EmbeddedFile", reader.Get<PdfName>(stream, "Type")?.Value);
        var parameters = reader.Get<PdfDictionary>(stream, "Params")!;
        Assert.Equal(Xml.Length, reader.Get<PdfNumber>(parameters, "Size")!.Value);
        Assert.Equal(MD5.HashData(Xml), reader.Get<PdfString>(parameters, "CheckSum")!.Bytes.ToArray());
        Assert.Equal("D:20261226083000+01'00'", Encoding.ASCII.GetString(reader.Get<PdfString>(parameters, "ModDate")!.Bytes.Span));
    }

    [Fact]
    public void A_file_added_under_a_name_already_taken_replaces_it_and_the_others_stay()
    {
        var document = Open(Sheets(1));
        Ok(document.AddAttachments([Invoice, Source], Noon));
        var first = Ok(document.SaveIncremental());

        var again = Open(first);
        Ok(again.AddAttachments([Invoice with { Content = Csv, Description = "Replaced" }], Noon));
        var read = Ok(again.ReadAttachments()); // before saving: the edit is seen
        Assert.Equal(["factur-x.xml", "source.csv"], read.Select(a => a.FileName));
        Assert.Equal(Csv, read[0].Content.ToArray());
        Assert.Equal("Replaced", read[0].Description);

        var reader = PdfDocumentReader.Open(Ok(again.SaveIncremental()));
        Assert.Equal(3, reader.Get<PdfArray>(reader.Catalog, "AF")!.Count); // the replaced file stays associated, as the earlier update said
    }

    [Fact]
    public void An_encrypted_document_embeds_the_files_under_its_key()
    {
        var encrypted = Ok(Open(Sheets(1)).Save(new PdfSaveOptions { Encryption = new PdfEncryption { OwnerPassword = "owner", UserPassword = "user" } }));
        var document = Open(encrypted, "user");
        Ok(document.AddAttachments([Invoice], Noon));
        var saved = Ok(document.SaveIncremental());

        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new ParsingOptions { Password = "user" });
        Assert.True(pig.Advanced.TryGetEmbeddedFiles(out var embedded));
        Assert.Equal(Xml, Assert.Single(embedded).Bytes.ToArray());
        Assert.Equal(PdfOpenFailure.PasswordRequired, PdfDocument.Open(saved).Error.Failure);
    }

    [Fact]
    public void A_document_with_no_files_reads_none()
        => Assert.Empty(Ok(Open(Sheets(1)).ReadAttachments()));

    [Fact]
    public void A_name_tree_whose_kids_repeat_and_loop_is_read_once_per_node_in_bounded_time()
    {
        var hostile = SharedKidsTree();
        var started = System.Diagnostics.Stopwatch.StartNew();

        var read = Ok(Open(hostile).ReadAttachments());

        Assert.Equal("looped.txt", Assert.Single(read).FileName);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5), $"took {started.Elapsed}");
    }

    [Fact]
    public void Attachments_without_a_name_or_a_type_are_refused_before_anything_is_written()
    {
        var document = Open(Sheets(1));
        Assert.Throws<ArgumentException>(() => document.AddAttachments([]));
        Assert.Throws<ArgumentException>(() => document.AddAttachments([Source with { FileName = "" }]));
        Assert.Throws<ArgumentException>(() => document.AddAttachments([Source with { MimeType = "" }]));
        Assert.Empty(Ok(document.ReadAttachments()));
    }

    /// <summary>
    ///     A document whose embedded files tree has a root with two kids that are the same node, and that node lists itself
    ///     twice as its kids: walked naively, 2^33 visits.
    /// </summary>
    private static byte[] SharedKidsTree()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 200, 200)));
            var stream = writer.File.WriteStream(new PdfDictionary().Set("Type", "EmbeddedFile"), "loop"u8);
            var specification = writer.File.Write(new PdfDictionary().Set("Type", "Filespec").SetText("F", "looped.txt")
                .Set("EF", new PdfDictionary().Set("F", stream)));
            var root = writer.File.Allocate();
            var node = writer.File.Allocate();
            writer.File.Write(node, new PdfDictionary()
                .Set("Names", new PdfArray().Add(new PdfString("looped.txt"u8.ToArray())).Add(specification))
                .Set("Kids", new PdfArray().Add(node).Add(node)));
            writer.File.Write(root, new PdfDictionary().Set("Kids", new PdfArray().Add(node).Add(node)));
            writer.Catalog.Set("Names", new PdfDictionary().Set("EmbeddedFiles", root));
            writer.Finish(null);
        }

        return output.ToArray();
    }
}
