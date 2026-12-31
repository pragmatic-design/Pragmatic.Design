using System.Text;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     The public-key security handler (Adobe.PubSec, adbe.pkcs7.s5): a file encrypted for recipients' certificates opens with
///     a recipient's certificate and private key, with that recipient's permissions; not without a certificate, nor with one
///     that is not a recipient, nor with the certificate alone. The sender needs only the certificates.
/// </summary>
public class CertificateEncryptionTests
{
    private static readonly System.Security.Cryptography.X509Certificates.X509Certificate2 Alice = TestRecipients.Issue("CN=Alice");
    private static readonly System.Security.Cryptography.X509Certificates.X509Certificate2 Bob = TestRecipients.Issue("CN=Bob");
    private static readonly System.Security.Cryptography.X509Certificates.X509Certificate2 Mallory = TestRecipients.Issue("CN=Mallory");

    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes256, "/V 5", "/AESV3")]
    [InlineData(PdfEncryptionAlgorithm.Aes128, "/V 4", "/AESV2")]
    public void A_recipient_opens_the_file_with_the_permissions_given_to_it(PdfEncryptionAlgorithm algorithm, string version, string method)
    {
        var saved = Encrypted(algorithm);

        var text = Encoding.Latin1.GetString(saved);
        Assert.Contains("/Adobe.PubSec", text, StringComparison.Ordinal);
        Assert.Contains("/adbe.pkcs7.s5", text, StringComparison.Ordinal);
        Assert.Contains(version, text, StringComparison.Ordinal);
        Assert.Contains(method, text, StringComparison.Ordinal);
        Assert.DoesNotContain("A sheets", text, StringComparison.Ordinal);

        var alice = OpenWith(saved, Alice);
        Assert.True(alice.IsEncrypted);
        Assert.Equal(PdfPermissions.All, alice.Permissions);
        Assert.Equal("Sheet 1 of A", Ok(alice.ExtractText(1)).Trim());
        var bob = OpenWith(saved, Bob);
        Assert.Equal(PdfPermissions.Print, bob.Permissions);
        Assert.Equal("Sheet 2 of A", Ok(bob.ExtractText(2)).Trim());
    }

    [Fact]
    public void Without_a_certificate_it_does_not_open()
        => Assert.Equal(PdfOpenFailure.CertificateRequired, PdfDocument.Open(Encrypted(PdfEncryptionAlgorithm.Aes256)).Error.Failure);

    [Fact]
    public void A_certificate_that_is_not_a_recipient_does_not_open_it()
    {
        var opened = PdfDocument.Open(Encrypted(PdfEncryptionAlgorithm.Aes256), new PdfOpenOptions { Certificate = Mallory });

        Assert.Equal(PdfOpenFailure.NotARecipient, opened.Error.Failure);
    }

    [Fact]
    public void A_recipient_certificate_without_its_private_key_does_not_open_it()
    {
        var opened = PdfDocument.Open(Encrypted(PdfEncryptionAlgorithm.Aes256), new PdfOpenOptions { Certificate = TestRecipients.PublicPart(Alice) });

        Assert.Equal(PdfOpenFailure.NotARecipient, opened.Error.Failure);
        Assert.Contains("private key", opened.Error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_recipient_with_every_permission_can_write_the_file_plain_and_one_without_cannot()
    {
        var saved = Encrypted(PdfEncryptionAlgorithm.Aes256);

        Assert.True(OpenWith(saved, Alice).CanRemoveEncryption);
        Assert.False(OpenWith(saved, Bob).CanRemoveEncryption);
        var plain = Ok(OpenWith(saved, Alice).Save(new PdfSaveOptions { RemoveEncryption = true }));
        Assert.Equal(["Sheet 1 of A", "Sheet 2 of A"], PageTexts(plain));
    }

    [Fact]
    public void An_incremental_save_stays_readable_by_the_recipient()
    {
        var document = OpenWith(Encrypted(PdfEncryptionAlgorithm.Aes256), Alice);
        Ok(document.AddAttachments([new PdfAttachment { FileName = "a.txt", Content = "attached"u8.ToArray() }]));

        var reopened = OpenWith(Ok(document.SaveIncremental()), Alice);
        Assert.Equal("attached"u8.ToArray(), Ok(reopened.ReadAttachments()).Single().Content.ToArray());
    }

    [Fact]
    public void Both_passwords_and_certificates_are_refused()
    {
        var document = Open(Sheets(1));

        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions
        {
            Encryption = new PdfEncryption { OwnerPassword = "owner" }, CertificateEncryption = For(PdfEncryptionAlgorithm.Aes256),
        }));
        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { CertificateEncryption = new PdfCertificateEncryption { Recipients = [] } }));
        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { CertificateEncryption = For(PdfEncryptionAlgorithm.Rc4) }));
    }

    private static PdfCertificateEncryption For(PdfEncryptionAlgorithm algorithm) => new()
    {
        Algorithm = algorithm,
        Recipients =
        [
            new PdfEncryptionRecipient { Certificate = TestRecipients.PublicPart(Alice) },
            new PdfEncryptionRecipient { Certificate = TestRecipients.PublicPart(Bob), Permissions = PdfPermissions.Print },
        ],
    };

    private static byte[] Encrypted(PdfEncryptionAlgorithm algorithm)
        => Ok(Open(Sheets(2)).Save(new PdfSaveOptions { CertificateEncryption = For(algorithm) }));

    private static PdfDocument OpenWith(byte[] pdf, System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
    {
        var opened = PdfDocument.Open(pdf, new PdfOpenOptions { Certificate = certificate });
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Reason : null);
        return opened.Value;
    }
}
