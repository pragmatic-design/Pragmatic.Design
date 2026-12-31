using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Security;
using Pragmatic.Pdf.Tests.Reading;
using UglyToad.PdfPig;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     Passwords of revisions 5 and 6 prepared with SASLprep (RFC 4013), as ISO 32000-2 §7.6.4.3.3 asks: the examples of RFC
///     4013 §3, the mappings NFKC alone does not make, the prohibited characters and the bidirectional rule; a file pyHanko
///     wrote with such a password opens with it; a file written here with one opens with the prepared form too.
/// </summary>
public class SaslPrepTests
{
    // The owner password of saslprep-aes-256.pdf (see the fixtures' README): an Ogham space mark, an o and a combining
    // acute accent, a soft hyphen. Prepared it is "pass wórd".
    private const string FixtureOwner = "pass wórd­";

    [Theory]
    [InlineData("I­X", "IX")] // RFC 4013 §3: soft hyphen mapped to nothing
    [InlineData("user", "user")]
    [InlineData("USER", "USER")]
    [InlineData("ª", "a")] // NFKC
    [InlineData("Ⅸ", "IX")] // NFKC
    [InlineData("a b", "a b")] // a non-ASCII space NFKC leaves alone
    [InlineData("a​b", "ab")] // zero width space: in B.1 and C.1.2, and B.1 is applied first
    [InlineData("a‍b", "ab")] // zero width joiner: B.1, mapped to nothing
    [InlineData("wórd", "wórd")]
    [InlineData("اب", "اب")] // all right-to-left
    public void A_password_is_prepared_as_rfc_4013_says(string password, string prepared)
        => Assert.Equal(prepared, SaslPrep.Prepare(password));

    [Theory]
    [InlineData("\u0007")] // RFC 4013 §3: an ASCII control character
    [InlineData("a\u0080b")] // a non-ASCII control character
    [InlineData("")] // private use
    [InlineData("a￾b")] // a non-character
    [InlineData("a‎b")] // a change of display direction (C.8)
    [InlineData("ا1")] // RFC 4013 §3: right-to-left first, not last
    [InlineData("اaب")] // right-to-left with a left-to-right character inside
    public void A_prohibited_password_is_refused(string password)
        => Assert.Null(SaslPrep.TryPrepare(password));

    [Fact]
    public void A_file_pyhanko_wrote_with_such_a_password_opens_with_it()
    {
        var bytes = ReaderTests.Bytes("saslprep-aes-256.pdf");

        var reader = PdfDocumentReader.Open(bytes, new PdfCredentials(FixtureOwner));
        Assert.True(reader.Security!.OpenedAsOwner);
        Assert.True(PdfDocumentReader.Open(bytes, new PdfCredentials("pass wórd")).Security!.OpenedAsOwner);
    }

    [Fact]
    public void A_file_written_here_with_such_a_password_opens_with_the_prepared_form()
    {
        var saved = Ok(Open(Sheets(1)).Save(new PdfSaveOptions
        {
            Encryption = new PdfEncryption { OwnerPassword = FixtureOwner, UserPassword = "us­er" },
        }));

        Assert.True(Open(saved, "pass wórd").IsEncrypted);
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new ParsingOptions { Password = "user" });
        Assert.Equal("Sheet 1 of A", pig.GetPage(1).Text.Trim());
    }

    [Fact]
    public void A_password_sasl_prep_prohibits_is_refused_when_writing()
    {
        var document = Open(Sheets(1));

        var refused = Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { Encryption = new PdfEncryption { OwnerPassword = "own\u0007er" } }));
        Assert.Contains("SASLprep", refused.Message, StringComparison.Ordinal);
    }
}
