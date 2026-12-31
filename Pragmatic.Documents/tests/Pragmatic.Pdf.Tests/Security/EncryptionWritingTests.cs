using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     A file the writer encrypts with AES-256 opens with either password, in our reader and in an independent one, and its
///     strings and streams come back as they were written; without the password it does not open.
/// </summary>
public class EncryptionWritingTests
{
    private const string Content = "72 72 100 50 re S";

    [Fact]
    public void An_aes_256_file_opens_with_the_user_password_in_an_independent_reader()
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(WriteEncrypted(), new ParsingOptions { Password = "user" });

        Assert.Equal(1, document.NumberOfPages);
        Assert.Equal("Sealed", document.Information.Title);
        Assert.Equal(["re", "S"], document.GetPage(1).Operations.Select(o => o.Operator).ToList());
    }

    [Theory]
    [InlineData("user")]
    [InlineData("owner")]
    public void Our_reader_decrypts_the_strings_and_the_streams_with_either_password(string password)
    {
        var reader = PdfDocumentReader.Open(WriteEncrypted(), password);

        Assert.True(reader.IsEncrypted);
        Assert.Equal("Sealed", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Info, "Title")!.Bytes.Span));
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Pages[0].Dictionary["Contents"]));
        Assert.Equal(Content, Encoding.ASCII.GetString(stream.Decode().Span));
    }

    [Fact]
    public void Without_the_password_the_file_does_not_open()
    {
        var bytes = WriteEncrypted();

        Assert.Throws<PdfReadException>(() => PdfDocumentReader.Open(bytes));
        Assert.Throws<PdfReadException>(() => PdfDocumentReader.Open(bytes, "wrong"));
    }

    [Fact]
    public void The_written_bytes_do_not_carry_the_text_in_the_clear()
    {
        var bytes = WriteEncrypted();

        Assert.DoesNotContain("Sealed", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexString(Encoding.ASCII.GetBytes("Sealed")), Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Encryption_set_up_after_an_object_was_written_is_refused()
    {
        using var output = new MemoryStream();
        using var writer = new PdfDocumentWriter(output);
        writer.File.Write(new PdfDictionary());

        Assert.Throws<InvalidOperationException>(() => writer.File.UseStandardEncryption(new PdfEncryption { UserPassword = "user", OwnerPassword = "owner" }));
    }

    private static byte[] WriteEncrypted()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            writer.File.UseStandardEncryption(new PdfEncryption { UserPassword = "user", OwnerPassword = "owner" });
            var stream = writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes(Content));
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 595.276, 841.89))
                .Set("Contents", stream));
            writer.Finish(new PdfDictionary().SetText("Title", "Sealed"));
        }

        return output.ToArray();
    }
}
