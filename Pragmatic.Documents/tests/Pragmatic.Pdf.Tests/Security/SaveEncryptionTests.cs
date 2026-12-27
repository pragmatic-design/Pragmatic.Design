using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Pragmatic.Pdf.Tests.Reading;
using UglyToad.PdfPig;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     Encryption through the public API: a document saved encrypted opens in PdfPig with either password and not without; the
///     permissions it states are the ones asked for, read from the file's bytes by the test; an encrypted document is saved
///     under a new key only when asked to; the permissions of a file opened are the ones its bytes state.
/// </summary>
public partial class SaveEncryptionTests
{
    private static readonly PdfEncryption Sealed = new()
    {
        OwnerPassword = "owner", UserPassword = "user", Permissions = PdfPermissions.Print | PdfPermissions.CopyContent,
    };

    [Theory]
    [InlineData("user")]
    [InlineData("owner")]
    public void A_document_saved_encrypted_opens_in_an_independent_reader_with_either_password(string password)
    {
        var saved = Ok(Open(Sheets(2)).Save(new PdfSaveOptions { Encryption = Sealed }));

        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new ParsingOptions { Password = password });
        Assert.True(pig.IsEncrypted);
        Assert.Equal(2, pig.NumberOfPages);
        Assert.Equal("Sheet 2 of A", pig.GetPage(2).Text.Trim());
        Assert.Equal("A sheets", pig.Information.Title);
        Assert.DoesNotContain("A sheets", Encoding.Latin1.GetString(saved), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_password_it_does_not_open()
    {
        var saved = Ok(Open(Sheets(1)).Save(new PdfSaveOptions { Encryption = Sealed }));

        var opened = PdfDocument.Open(saved);
        Assert.True(opened.IsFailure);
        Assert.Equal(PdfOpenFailure.PasswordRequired, opened.Error.Failure);
    }

    [Fact]
    public void The_permissions_written_are_the_ones_asked_for()
    {
        var saved = Ok(Open(Sheets(1)).Save(new PdfSaveOptions { Encryption = Sealed }));

        // -3884 is 0xFFFFF0D4: the reserved bits set, print (bit 3) and copy (bit 5).
        Assert.Equal(-3884, StatedP(saved));
        var reopened = Open(saved, "user");
        Assert.Equal(PdfPermissions.Print | PdfPermissions.CopyContent, reopened.Permissions);
        Assert.True(reopened.IsEncrypted);
    }

    [Fact]
    public void An_encrypted_document_is_written_under_a_new_key_only_when_asked()
    {
        var document = Open(ReaderTests.Bytes("sample-aes-256-user.pdf"), "secret");

        Assert.Throws<InvalidOperationException>(() => document.Save());
        var saved = Ok(document.Save(new PdfSaveOptions { Encryption = Sealed }));

        Assert.True(PdfDocument.Open(saved, new PdfOpenOptions { Password = "secret" }).IsFailure);
        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new ParsingOptions { Password = "user" });
        using var original = UglyToad.PdfPig.PdfDocument.Open(ReaderTests.Bytes("sample-aes-256-user.pdf"), new ParsingOptions { Password = "secret" });
        Assert.Equal(original.GetPage(1).Text, pig.GetPage(1).Text);
    }

    [Theory]
    [InlineData("sample-aes-256-user.pdf", "secret")]
    [InlineData("sample-rc4-128.pdf", null)]
    [InlineData("sample-aes-128.pdf", null)]
    public void The_permissions_of_a_file_opened_are_the_ones_its_bytes_state(string file, string? password)
    {
        var bytes = ReaderTests.Bytes(file);

        Assert.Equal((PdfPermissions)StatedP(bytes) & PdfPermissions.All, Open(bytes, password).Permissions);
    }

    [Fact]
    public void A_document_that_is_not_encrypted_allows_everything()
        => Assert.Equal(PdfPermissions.All, Open(Sheets(1)).Permissions);

    [Fact]
    public void An_empty_owner_password_is_refused()
    {
        var document = Open(Sheets(1));
        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { Encryption = new PdfEncryption { OwnerPassword = "" } }));
    }

    /// <summary>The /P of the file's encryption dictionary, which is never encrypted, read from its bytes.</summary>
    private static int StatedP(byte[] pdf)
    {
        var match = PPattern().Match(Encoding.Latin1.GetString(pdf));
        Assert.True(match.Success, "no /P in the file's bytes");
        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"/P\s*(-?\d+)")]
    private static partial Regex PPattern();
}
