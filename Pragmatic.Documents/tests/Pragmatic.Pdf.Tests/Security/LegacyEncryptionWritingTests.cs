using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     AES-128 (revision 4, crypt filters) and RC4-128 (revision 3) written for older readers: the file opens in PdfPig with
///     either password, its dictionary states the revision and the method, its permissions are the ones asked for, and the
///     text is not in the clear. RC4 has no crypt filters, so the options that need them are refused with it.
/// </summary>
public partial class LegacyEncryptionWritingTests
{
    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes128, "user")]
    [InlineData(PdfEncryptionAlgorithm.Aes128, "owner")]
    [InlineData(PdfEncryptionAlgorithm.Rc4, "user")]
    [InlineData(PdfEncryptionAlgorithm.Rc4, "owner")]
    public void A_legacy_file_opens_in_an_independent_reader_with_either_password(PdfEncryptionAlgorithm algorithm, string password)
    {
        var saved = Save(algorithm);

        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new ParsingOptions { Password = password });
        Assert.True(pig.IsEncrypted);
        Assert.Equal("Sheet 2 of A", pig.GetPage(2).Text.Trim());
        Assert.Equal("A sheets", pig.Information.Title);
        Assert.DoesNotContain("A sheets", Encoding.Latin1.GetString(saved), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes128, "4", "4", "128", "AESV2")]
    [InlineData(PdfEncryptionAlgorithm.Rc4, "2", "3", "128", null)]
    public void The_dictionary_states_the_revision_and_the_method(PdfEncryptionAlgorithm algorithm, string v, string r, string length, string? method)
    {
        var text = Encoding.Latin1.GetString(Save(algorithm));

        Assert.Equal(v, Entry(text, "V"));
        Assert.Equal(r, Entry(text, "R"));
        Assert.Equal(length, Entry(text, "Length"));
        if (method is null)
            Assert.DoesNotContain("/CFM", text, StringComparison.Ordinal);
        else
            Assert.Contains("/CFM /" + method, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes128)]
    [InlineData(PdfEncryptionAlgorithm.Rc4)]
    public void Our_reader_opens_it_with_the_permissions_asked_for(PdfEncryptionAlgorithm algorithm)
    {
        var saved = Save(algorithm);

        var reopened = Open(saved, "user");
        Assert.Equal(PdfPermissions.Print | PdfPermissions.FillForms, reopened.Permissions);
        Assert.Equal(["Sheet 1 of A", "Sheet 2 of A"], [.. Enumerable.Range(1, 2).Select(n => Ok(reopened.ExtractText(n)).Trim())]);
        Assert.True(Open(saved, "owner").IsEncrypted);
        Assert.Equal(PdfOpenFailure.WrongPassword, PdfDocument.Open(saved, new PdfOpenOptions { Password = "wrong" }).Error.Failure);
    }

    [Fact]
    public void Rc4_refuses_what_needs_crypt_filters()
    {
        var document = Open(Sheets(1));

        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { Encryption = Encryption(PdfEncryptionAlgorithm.Rc4) with { EncryptMetadata = false } }));
        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { Encryption = Encryption(PdfEncryptionAlgorithm.Rc4) with { EmbeddedFilesOnly = true } }));
    }

    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes128)]
    [InlineData(PdfEncryptionAlgorithm.Rc4)]
    public void A_legacy_revision_refuses_a_password_past_latin_1(PdfEncryptionAlgorithm algorithm)
    {
        var document = Open(Sheets(1));

        var error = Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { Encryption = Encryption(algorithm) with { UserPassword = "пароль" } }));
        Assert.Contains("Latin-1", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => document.Save(new PdfSaveOptions { Encryption = Encryption(algorithm) with { OwnerPassword = "密码" } }));
        Ok(document.Save(new PdfSaveOptions { Encryption = Encryption(algorithm) with { UserPassword = "café" } })); // é is Latin-1
    }

    internal static PdfEncryption Encryption(PdfEncryptionAlgorithm algorithm) => new()
    {
        OwnerPassword = "owner", UserPassword = "user", Permissions = PdfPermissions.Print | PdfPermissions.FillForms, Algorithm = algorithm,
    };

    private static byte[] Save(PdfEncryptionAlgorithm algorithm)
        => Ok(Open(Sheets(2)).Save(new PdfSaveOptions { Encryption = Encryption(algorithm) }));

    private static string Entry(string text, string key)
    {
        var match = Regex.Match(text, "/Filter\\s*/Standard[\\s\\S]*?>>\\s*>>|/Filter\\s*/Standard[\\s\\S]*?>>");
        Assert.True(match.Success, "no standard encryption dictionary in the file's bytes");
        var entry = Regex.Match(match.Value, "/" + key + "\\s+(\\d+)");
        Assert.True(entry.Success, $"no /{key} in the encryption dictionary");
        return entry.Groups[1].Value;
    }
}
