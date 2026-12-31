using System.Text;
using Pragmatic.Pdf.Tests.Reading;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     A file written without its encryption: allowed to whoever opened it with the owner password, and with the user password
///     only when the file already allowed everything, since a plain copy, or one under a key of one's own, allows everything.
///     The copy has no <c>/Encrypt</c> and the same text and fields.
/// </summary>
public class RemoveEncryptionTests
{
    private static readonly PdfEncryption Restricted = new() { OwnerPassword = "owner", UserPassword = "user", Permissions = PdfPermissions.Print };

    [Fact]
    public void With_the_owner_password_the_copy_has_no_encryption_and_the_same_text_and_fields()
    {
        var original = Open(ReaderTests.Bytes("form-pymupdf.pdf"));
        var encrypted = Ok(original.Save(new PdfSaveOptions { Encryption = Restricted }));

        var opened = Open(encrypted, "owner");
        Assert.True(opened.CanRemoveEncryption);
        var plain = Ok(opened.Save(new PdfSaveOptions { RemoveEncryption = true }));

        Assert.DoesNotContain("/Encrypt", Encoding.Latin1.GetString(plain), StringComparison.Ordinal);
        var reopened = Open(plain);
        Assert.False(reopened.IsEncrypted);
        Assert.Equal(Ok(original.ExtractText()), Ok(reopened.ExtractText()));
        Assert.Equal(
            Ok(original.ReadFields()).Select(f => (f.Name, f.Value)),
            Ok(reopened.ReadFields()).Select(f => (f.Name, f.Value)));
    }

    [Fact]
    public void With_the_user_password_of_a_restricted_file_it_is_refused()
    {
        var encrypted = Ok(Open(Sheets(1)).Save(new PdfSaveOptions { Encryption = Restricted }));

        var opened = Open(encrypted, "user");
        Assert.False(opened.CanRemoveEncryption);
        var refused = Assert.Throws<InvalidOperationException>(() => opened.Save(new PdfSaveOptions { RemoveEncryption = true }));
        Assert.Contains("owner password", refused.Message, StringComparison.Ordinal);
        // A new key of one's own would give every permission as well.
        Assert.Throws<InvalidOperationException>(() => opened.Save(new PdfSaveOptions { Encryption = new PdfEncryption { OwnerPassword = "mine" } }));
    }

    [Fact]
    public void With_the_user_password_of_a_file_that_allows_everything_it_is_allowed()
    {
        var encrypted = Ok(Open(Sheets(1)).Save(new PdfSaveOptions { Encryption = Restricted with { Permissions = PdfPermissions.All } }));

        var opened = Open(encrypted, "user");
        Assert.True(opened.CanRemoveEncryption);
        Assert.False(Open(Ok(opened.Save(new PdfSaveOptions { RemoveEncryption = true }))).IsEncrypted);
    }

    [Fact]
    public void A_file_that_is_not_encrypted_can_always_be_written_plain()
        => Assert.True(Open(Sheets(1)).CanRemoveEncryption);
}
