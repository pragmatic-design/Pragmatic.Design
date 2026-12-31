using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Tests.Security;
using Pragmatic.Result;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The encryption this library writes and reads, checked against pyHanko and PyMuPDF in the pinned image: a file encrypted
///     for a certificate opens in pyHanko with the recipient's key and one pyHanko encrypts opens here; AES-128 and RC4 files
///     open in MuPDF with the permissions they were given; a password prepared with SASLprep opens in pyHanko; and the
///     SASLprep tables are the ones Python's stringprep builds. MuPDF has no public-key handler at all, which its control shows.
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyHankoEncryptionTests(PyHankoFixture pyHanko)
{
    private static readonly X509Certificate2 Alice = TestRecipients.Issue("CN=Alice, O=Pragmatic");
    private static readonly X509Certificate2 Mallory = TestRecipients.Issue("CN=Mallory, O=Pragmatic");
    private const PdfPermissions Restricted = PdfPermissions.Print | PdfPermissions.FillForms;

    [Fact]
    public async Task A_file_encrypted_here_for_a_certificate_opens_in_pyhanko_with_the_recipients_key()
    {
        var encrypted = EncryptedFor(Alice, Restricted);

        var opened = await PubkeyRead(encrypted, Alice);

        Assert.NotEqual("FAILED", opened.GetProperty("status").GetString());
        Assert.Equal(Restricted, (PdfPermissions)opened.GetProperty("permissions").GetInt64() & PdfPermissions.All);
        Assert.Equal("Accessible report", opened.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Pyhanko_does_not_open_it_with_the_key_of_someone_who_is_not_a_recipient()
    {
        var opened = await PubkeyRead(EncryptedFor(Alice, Restricted), Mallory);

        Assert.Equal("FAILED", opened.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_file_pyhanko_encrypts_for_a_certificate_opens_here_with_the_recipients_key()
    {
        var plain = Sample();
        var written = await pyHanko.EncryptionAsync("pubkey-write", ["{plain.pdf}", "{encrypted.pdf}", "{alice.pem}"],
            ("plain.pdf", plain), ("alice.pem", Pem(Alice)));
        var encrypted = await pyHanko.ReadAsync(written.GetProperty("written").GetString()!);
        Assert.Contains("/Adobe.PubSec", Encoding.Latin1.GetString(encrypted), StringComparison.Ordinal);

        var document = PdfDocument.Open(encrypted, new PdfOpenOptions { Certificate = Alice }).Value;

        Assert.Equal(PdfPermissions.All & ~PdfPermissions.CopyContent, document.Permissions);
        Assert.Equal("Accessible report", document.Metadata.Title);
        Assert.Equal(Text(PdfDocument.Open(plain).Value), Text(document));
        Assert.True(PdfDocument.Open(encrypted, new PdfOpenOptions { Certificate = Mallory }).IsFailure);
    }

    [Fact]
    public async Task Mupdf_has_no_public_key_handler_so_it_opens_neither_our_certificate_file_nor_pyhankos()
    {
        var written = await pyHanko.EncryptionAsync("pubkey-write", ["{plain.pdf}", "{encrypted.pdf}", "{alice.pem}"],
            ("plain.pdf", Sample()), ("alice.pem", Pem(Alice)));
        var theirs = await pyHanko.ReadAsync(written.GetProperty("written").GetString()!);

        foreach (var file in new[] { EncryptedFor(Alice, PdfPermissions.All), theirs })
        {
            var opened = await pyHanko.EncryptionAsync("mupdf-open", ["{file.pdf}"], ("file.pdf", file));
            Assert.False(opened.GetProperty("opened").GetBoolean(), opened.ToString());
        }
    }

    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes128, "Standard V4 R4 128-bit AES")]
    [InlineData(PdfEncryptionAlgorithm.Rc4, "Standard V2 R3 128-bit RC4")]
    [InlineData(PdfEncryptionAlgorithm.Aes256, "Standard V5 R6 256-bit AES")]
    public async Task A_password_file_opens_in_mupdf_with_the_permissions_it_was_given(PdfEncryptionAlgorithm algorithm, string named)
    {
        var plain = Sample();
        var encrypted = PdfDocument.Open(plain).Value.Save(new PdfSaveOptions
        {
            Encryption = new PdfEncryption { UserPassword = "user", OwnerPassword = "owner", Permissions = Restricted, Algorithm = algorithm },
        }).Value;

        var asUser = await pyHanko.EncryptionAsync("mupdf", ["{file.pdf}", "user"], ("file.pdf", encrypted));
        var wrong = await pyHanko.EncryptionAsync("mupdf", ["{file.pdf}", "nobody"], ("file.pdf", encrypted));
        var control = await pyHanko.EncryptionAsync("mupdf", ["{file.pdf}", ""], ("file.pdf", plain));

        Assert.True(asUser.GetProperty("needs_pass").GetBoolean());
        Assert.Equal(2, asUser.GetProperty("authenticated").GetInt32() & 6); // MuPDF: 2 user, 4 owner
        Assert.Equal(Restricted, (PdfPermissions)asUser.GetProperty("permissions").GetInt32() & PdfPermissions.All);
        Assert.Equal(named, asUser.GetProperty("encryption").GetString());
        Assert.Equal(control.GetProperty("text").GetString(), asUser.GetProperty("text").GetString());
        Assert.False(string.IsNullOrWhiteSpace(control.GetProperty("text").GetString()));
        Assert.Equal(0, wrong.GetProperty("authenticated").GetInt32());
    }

    [Fact]
    public async Task A_password_prepared_with_saslprep_opens_in_pyhanko_in_its_prepared_form()
    {
        var encrypted = PdfDocument.Open(Sample()).Value.Save(new PdfSaveOptions
        {
            Encryption = new PdfEncryption { UserPassword = "", OwnerPassword = "pass wórd­" },
        }).Value;

        var prepared = await pyHanko.EncryptionAsync("password", ["{file.pdf}", "pass wórd"], ("file.pdf", encrypted));
        var raw = await pyHanko.EncryptionAsync("password", ["{file.pdf}", "pass wórd­"], ("file.pdf", encrypted));
        var wrong = await pyHanko.EncryptionAsync("password", ["{file.pdf}", "pass word"], ("file.pdf", encrypted));

        Assert.Equal("OWNER", prepared.GetProperty("status").GetString());
        Assert.Equal("OWNER", raw.GetProperty("status").GetString());
        Assert.Equal("FAILED", wrong.GetProperty("status").GetString()); // the space alone, without the prepared accent, is another password
    }

    [Fact]
    public async Task The_saslprep_tables_are_the_ones_pythons_stringprep_builds()
    {
        var expected = await pyHanko.PrintAsync("saslprep_tables.py");
        var committed = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Expected", "SaslPrepTables.cs"));

        Assert.Equal(Lines(expected), Lines(committed));
    }

    private Task<JsonElement> PubkeyRead(byte[] encrypted, X509Certificate2 recipient)
        => pyHanko.EncryptionAsync("pubkey-read", ["{file.pdf}", "{cert.pem}", "{key.pem}"],
            ("file.pdf", encrypted), ("cert.pem", Pem(recipient)), ("key.pem", KeyPem(recipient)));

    private static byte[] EncryptedFor(X509Certificate2 recipient, PdfPermissions permissions)
        => PdfDocument.Open(Sample()).Value.Save(new PdfSaveOptions
        {
            CertificateEncryption = new PdfCertificateEncryption
            {
                Recipients = [new PdfEncryptionRecipient { Certificate = TestRecipients.PublicPart(recipient), Permissions = permissions }],
            },
        }).Value;

    private static byte[] Sample() => PdfRenderer.Render(RichSample.Build(), RichSample.Resources, new PdfRenderOptions { PreferPackagedFonts = true });

    private static string Text(PdfDocument document)
        => string.Join("\n", Enumerable.Range(1, document.PageCount).Select(n => document.ExtractText(n).Value));

    private static byte[] Pem(X509Certificate2 certificate) => Encoding.ASCII.GetBytes(certificate.ExportCertificatePem());

    private static byte[] KeyPem(X509Certificate2 certificate)
    {
        using var key = certificate.GetRSAPrivateKey() ?? throw new InvalidOperationException("The recipient has no RSA key.");
        return Encoding.ASCII.GetBytes(key.ExportPkcs8PrivateKeyPem());
    }

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
}
