using Pragmatic.Pdf.Tests.Reading;
using UglyToad.PdfPig.Annotations;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Signing: a visible PAdES signature and an invisible PKCS#7 one, RSA and ECDSA, checked by the library and by the
///     framework's <c>SignedCms</c> over byte ranges the test cuts out itself; a second signature keeps the first valid; a byte
///     changed after signing is found; an encrypted file signed under its key.
/// </summary>
public class SigningTests
{
    [Fact]
    public void A_visible_pades_signature_verifies_and_covers_the_whole_file()
    {
        using var certificate = Rsa();
        var document = Open(Sheets(2));
        Signed(document.Sign(certificate, new PdfSignatureOptions
        {
            Bounds = new PdfRectangle(300, 600, 540, 660), Reason = "Approval", Location = "Milan", SigningTime = Noon,
        }));
        var signed = Ok(document.SaveIncremental());

        var signature = Assert.Single(Ok(Open(signed).ReadSignatures()));
        Assert.Equal(("Signature1", "ETSI.CAdES.detached", "Test Signer"), (signature.FieldName, signature.SubFilter, signature.SignerName));
        Assert.Equal(("Approval", "Milan", Noon), (signature.Reason, signature.Location, signature.Time));
        Assert.True(signature.CoversWholeDocument);
        Assert.True(signature.IsValid, signature.Problem);
        Assert.Equal(certificate.Thumbprint, signature.Signer!.Thumbprint);
        Assert.Null(signature.Timestamp);

        // The framework's CMS reader agrees, over the byte range the file states, which runs to its end.
        Assert.Single(VerifyWithSignedCms(signed).SignerInfos);
        var range = ByteRange(signed);
        Assert.Equal((0L, signed.LongLength), (range[0], range[2] + range[3]));

        // The widget is on the page, and its appearance shows the signer: PdfPig reads it once flattened into the page.
        using (var pig = UglyToad.PdfPig.PdfDocument.Open(signed))
            Assert.Contains(pig.GetPage(1).GetAnnotations(), a => a.Type == AnnotationType.Widget);
        var flat = Open(signed);
        Ok(flat.FlattenFields());
        Assert.Contains("Test Signer", PageTexts(Ok(flat.Save()))[0], StringComparison.Ordinal);
    }

    [Fact]
    public void An_invisible_pkcs7_signature_with_an_ecdsa_key_verifies()
    {
        using var certificate = Ecdsa();
        var document = Open(Sheets(1));
        Signed(document.Sign(certificate, new PdfSignatureOptions { Format = PdfSignatureFormat.Pkcs7, FieldName = "Sig" }));
        var signed = Ok(document.SaveIncremental());

        var signature = Assert.Single(Ok(Open(signed).ReadSignatures()));
        Assert.Equal(("Sig", "adbe.pkcs7.detached"), (signature.FieldName, signature.SubFilter));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.NotNull(signature.SigningTime);
        VerifyWithSignedCms(signed);
        var field = Assert.Single(Ok(Open(signed).ReadFields()));
        Assert.Equal((PdfFieldType.Signature, "Sig"), (field.Type, field.Name));
    }

    [Fact]
    public void An_empty_signature_field_is_the_one_signed_and_a_signed_one_is_refused()
    {
        var document = Open(Sheets(1));
        Assert.True(document.AddFields([
            new PdfFieldDefinition { Name = "ceo", Type = PdfFieldType.Signature, Page = 1, Bounds = new PdfRectangle(72, 500, 300, 560) },
            new PdfFieldDefinition { Name = "city", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 400, 300, 424) },
        ]).IsSuccess);
        using var certificate = Rsa();
        Signed(document.Sign(certificate, new PdfSignatureOptions { FieldName = "ceo", SignerName = "The CEO" }));
        var signed = Ok(document.SaveIncremental());

        var signature = Assert.Single(Ok(Open(signed).ReadSignatures()));
        Assert.Equal(("ceo", "The CEO"), (signature.FieldName, signature.SignerName));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.Single(Ok(Open(signed).ReadFields()), f => f.Type == PdfFieldType.Signature);

        Assert.Equal(PdfSignatureFailure.AlreadySigned, Refused(document.Sign(certificate, new PdfSignatureOptions { FieldName = "ceo" })).Failure);
        Assert.Equal(PdfSignatureFailure.NotASignatureField, Refused(document.Sign(certificate, new PdfSignatureOptions { FieldName = "city" })).Failure);
        Assert.Equal(signed, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void A_second_signature_keeps_the_first_valid_and_a_changed_byte_is_found()
    {
        using var first = Rsa();
        using var second = Ecdsa();
        var document = Open(Sheets(1));
        Signed(document.Sign(first, new PdfSignatureOptions { FieldName = "First", Bounds = new PdfRectangle(72, 600, 300, 640) }));
        var once = Ok(document.SaveIncremental());
        Signed(document.Sign(second, new PdfSignatureOptions { FieldName = "Second", Bounds = new PdfRectangle(320, 600, 540, 640) }));
        var twice = Ok(document.SaveIncremental());

        Assert.Equal(once, twice[..once.Length]);
        var signatures = Ok(Open(twice).ReadSignatures());
        Assert.Equal(["First", "Second"], signatures.Select(s => s.FieldName));
        Assert.All(signatures, s => Assert.True(s.IsValid, s.Problem));
        Assert.Equal([false, true], signatures.Select(s => s.CoversWholeDocument));
        VerifyWithSignedCms(twice, 0);
        VerifyWithSignedCms(twice, 1);

        // A byte of the first revision, the header's minor version (%PDF-1.x): both signatures cover it, and the file still opens.
        var tampered = (byte[])twice.Clone();
        Assert.True(tampered.AsSpan().StartsWith("%PDF-1."u8));
        tampered[7] = tampered[7] == (byte)'7' ? (byte)'6' : (byte)'7';
        var after = Ok(Open(tampered).ReadSignatures());
        Assert.All(after, s => Assert.False(s.DigestMatches));
        Assert.All(after, s => Assert.NotNull(s.Problem));
    }

    [Fact]
    public void An_encrypted_file_is_signed_under_its_key_with_its_edits()
    {
        var document = Open(ReaderTests.Bytes("sample-aes-256-user.pdf"), "secret");
        Assert.True(document.FillFields(new Dictionary<string, string?>()).IsSuccess);
        Assert.True(document.AddFields([new PdfFieldDefinition { Name = "note", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 72, 300, 96), Value = "Approved" }]).IsSuccess);
        using var certificate = Rsa();
        Signed(document.Sign(certificate, new PdfSignatureOptions { Bounds = new PdfRectangle(320, 72, 540, 120), Reason = "Checked" }));
        var signed = Ok(document.SaveIncremental());

        var reopened = Open(signed, "secret");
        var signature = Assert.Single(Ok(reopened.ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.Equal("Checked", signature.Reason);
        Assert.Contains(Ok(reopened.ReadFields()), f => f.Name == "note" && f.Value == "Approved");
        VerifyWithSignedCms(signed);
        using var pig = UglyToad.PdfPig.PdfDocument.Open(signed, new UglyToad.PdfPig.ParsingOptions { Password = "secret" });
        Assert.Contains(pig.GetPage(1).GetAnnotations(), a => a.Type == AnnotationType.Widget);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_signature_another_producer_made_with_sha_384_is_verified(bool signedAttributes)
    {
        // The test signs the file's byte range with the framework's CmsSigner and puts that CMS in place of the library's:
        // with signed attributes (the signing time among them), or with the signature over the content's digest alone.
        using var certificate = Rsa();
        var document = Open(Sheets(1));
        Signed(document.Sign(certificate));
        var signed = Ok(document.SaveIncremental());
        var cms = new System.Security.Cryptography.Pkcs.SignedCms(new System.Security.Cryptography.Pkcs.ContentInfo(Covered(signed)), detached: true);
        var signer = new System.Security.Cryptography.Pkcs.CmsSigner(certificate) { DigestAlgorithm = new System.Security.Cryptography.Oid("2.16.840.1.101.3.4.2.2") };
        if (signedAttributes)
            signer.SignedAttributes.Add(new System.Security.Cryptography.Pkcs.Pkcs9SigningTime(Noon.UtcDateTime));
        cms.ComputeSignature(signer);
        var hex = System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(cms.Encode()));
        var range = ByteRange(signed);
        Assert.True(hex.Length <= range[2] - range[1] - 2, "the framework's CMS does not fit the room");
        var swapped = (byte[])signed.Clone();
        swapped.AsSpan((int)range[1] + 1, (int)(range[2] - range[1] - 2)).Fill((byte)'0');
        hex.CopyTo(swapped, range[1] + 1);

        var signature = Assert.Single(Ok(Open(swapped).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.Equal(certificate.Thumbprint, signature.Signer!.Thumbprint);
        Assert.Equal(signedAttributes ? Noon : null, signature.SigningTime);

        // The same CMS over bytes changed after it: the digest no longer matches, in either form.
        swapped[7] ^= 1;
        Assert.False(Assert.Single(Ok(Open(swapped).ReadSignatures())).IsValid);
    }

    [Fact]
    public void Programmer_errors_throw()
    {
        using var withKey = Rsa();
        using var withoutKey = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(withKey.RawData);
        var document = Open(Sheets(1));
        Assert.Throws<ArgumentException>(() => document.Sign(withoutKey));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Sign(withKey, new PdfSignatureOptions { Page = 2 }));
        Assert.Throws<ArgumentException>(() => document.Sign(withKey, new PdfSignatureOptions { FieldName = "" }));
        Assert.Throws<ArgumentNullException>(() => document.Sign((System.Security.Cryptography.X509Certificates.X509Certificate2)null!));
        Assert.Throws<ArgumentNullException>(() => document.Sign((IPdfSignatureProvider)null!));
    }
}
