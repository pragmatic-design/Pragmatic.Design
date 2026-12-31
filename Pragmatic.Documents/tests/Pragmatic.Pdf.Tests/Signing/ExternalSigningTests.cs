using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Signing with a key the process does not hold: the two steps (the hash out, the signature or a whole CMS back in), a
///     provider that signs a hash, a time-stamp's room measured by asking for one, and an image in a visible signature. Each
///     result is checked by the library and by the framework's <c>SignedCms</c>; each wrong answer is refused with the
///     document left as it was.
/// </summary>
public class ExternalSigningTests
{
    private static readonly DateTimeOffset HalfPast = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60);

    [Theory]
    [InlineData("rsa")]
    [InlineData("ecdsa")]
    public void A_signature_value_made_elsewhere_over_the_hash_handed_out_verifies(string kind)
    {
        using var withKey = kind == "rsa" ? Rsa() : Ecdsa();
        using var publicOnly = X509CertificateLoader.LoadCertificate(withKey.RawData);
        var document = Open(Sheets(1));
        var prepared = Prepared(document.PrepareSignature(publicOnly, new PdfSignatureOptions { Reason = "Remote", SigningTime = Noon }));
        Assert.Equal(32, prepared.HashToSign.Length);
        Assert.Equal(32, prepared.DocumentDigest.Length);

        // What an HSM returns: a raw value over the hash, ECDSA as r ‖ s.
        var value = new SoftwareSignatureProvider(withKey).SignHash(prepared.HashToSign);
        Signed(document.EmbedSignature(prepared, value));
        var signed = Ok(document.SaveIncremental());

        var signature = Assert.Single(Ok(Open(signed).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.True(signature.CoversWholeDocument);
        Assert.Equal(("Remote", withKey.Thumbprint), (signature.Reason, signature.Signer!.Thumbprint));
        VerifyWithSignedCms(signed);
        Assert.Equal(prepared.DocumentDigest, SHA256.HashData(Covered(signed)));
    }

    [Fact]
    public void A_whole_cms_from_a_signing_service_is_embedded_as_it_came()
    {
        using var withKey = Rsa("CN=Remote Service");
        using var publicOnly = X509CertificateLoader.LoadCertificate(withKey.RawData);
        var document = Open(Sheets(2));
        var prepared = Prepared(document.PrepareSignature(publicOnly, new PdfSignatureOptions { Format = PdfSignatureFormat.Pkcs7 }));
        var cms = ServiceCms.Over(prepared.DocumentDigest, withKey);

        Signed(document.EmbedCms(prepared, cms));
        var signed = Ok(document.SaveIncremental());

        Assert.Equal(cms, Cms(signed));
        var signature = Assert.Single(Ok(Open(signed).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        VerifyWithSignedCms(signed);
    }

    [Fact]
    public void A_value_or_a_cms_that_does_not_verify_is_refused_and_the_document_is_left_as_it_was()
    {
        using var withKey = Rsa();
        using var other = Rsa("CN=Someone Else");
        using var publicOnly = X509CertificateLoader.LoadCertificate(withKey.RawData);
        var original = Sheets(1);
        var document = Open(original);
        var prepared = Prepared(document.PrepareSignature(publicOnly));

        var wrongKey = new SoftwareSignatureProvider(other).SignHash(prepared.HashToSign);
        Assert.Equal(PdfSignatureFailure.SignatureInvalid, Refused(document.EmbedSignature(prepared, wrongKey)).Failure);
        var wrongDigest = ServiceCms.Over(new byte[32], withKey);
        Assert.Equal(PdfSignatureFailure.SignatureInvalid, Refused(document.EmbedCms(prepared, wrongDigest)).Failure);
        var tooLarge = new byte[prepared.Room + 1];
        Assert.Equal(PdfSignatureFailure.SignatureTooLarge, Refused(document.EmbedCms(prepared, tooLarge)).Failure);

        Assert.Equal(original, Ok(document.SaveIncremental()));
        Assert.Empty(Ok(document.ReadSignatures()));

        // The prepared signature is still good after the refusals.
        Signed(document.EmbedSignature(prepared, new SoftwareSignatureProvider(withKey).SignHash(prepared.HashToSign)));
        Assert.True(Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures())).IsValid);
    }

    [Fact]
    public void A_document_changed_after_the_hash_was_handed_out_cannot_take_the_signature()
    {
        using var withKey = Rsa();
        var document = Open(Sheets(2));
        var prepared = Prepared(document.PrepareSignature(X509CertificateLoader.LoadCertificate(withKey.RawData)));
        document.DeletePages([2]);

        var value = new SoftwareSignatureProvider(withKey).SignHash(prepared.HashToSign);
        Assert.Throws<InvalidOperationException>(() => document.EmbedSignature(prepared, value));
    }

    [Fact]
    public void Edits_made_before_the_hash_was_handed_out_are_in_what_is_signed()
    {
        using var withKey = Rsa();
        var document = Open(Sheets(3));
        document.DeletePages([3]);
        var prepared = Prepared(document.PrepareSignature(X509CertificateLoader.LoadCertificate(withKey.RawData)));
        Signed(document.EmbedSignature(prepared, new SoftwareSignatureProvider(withKey).SignHash(prepared.HashToSign)));

        var signed = Open(Ok(document.SaveIncremental()));
        Assert.Equal(2, signed.PageCount);
        Assert.True(Assert.Single(Ok(signed.ReadSignatures())).IsValid);
    }

    [Theory]
    [InlineData("rsa")]
    [InlineData("ecdsa")]
    public void A_provider_that_signs_a_hash_signs_in_one_call(string kind)
    {
        using var withKey = kind == "rsa" ? Rsa() : Ecdsa();
        var provider = new SoftwareSignatureProvider(withKey);
        var document = Open(Sheets(1));
        Signed(document.Sign(provider, new PdfSignatureOptions { Bounds = new PdfRectangle(72, 72, 272, 132) }));
        var signed = Ok(document.SaveIncremental());

        Assert.Equal(1, provider.Calls);
        Assert.True(Assert.Single(Ok(Open(signed).ReadSignatures())).IsValid);
        VerifyWithSignedCms(signed);
    }

    [Fact]
    public void A_provider_that_answers_with_a_wrong_value_is_refused()
    {
        using var withKey = Rsa();
        var original = Sheets(1);
        var document = Open(original);
        var refused = Refused(document.Sign(new SoftwareSignatureProvider(withKey) { Garbage = true }));
        Assert.Equal(PdfSignatureFailure.SignatureInvalid, refused.Failure);
        Assert.Equal(original, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void A_token_larger_than_the_room_kept_fits_once_the_room_is_measured()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Test TSA", timestamping: true);
        var tsa = new InProcessAuthority(tsaCertificate, HalfPast) { Padding = 12 * 1024 };

        var fixedRoom = Refused(Open(Sheets(1)).Sign(signer, new PdfSignatureOptions { Timestamp = tsa }));
        Assert.Equal(PdfSignatureFailure.TimestampFailed, fixedRoom.Failure);

        var requests = tsa.Requests;
        var document = Open(Sheets(1));
        Signed(document.Sign(signer, new PdfSignatureOptions { Timestamp = tsa, MeasureTimestampRoom = true }));
        Assert.Equal(requests + 2, tsa.Requests); // the probe, then the token

        var signature = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.True(signature.Timestamp!.IsValid, signature.Timestamp.Problem);
    }

    [Fact]
    public void A_measured_room_is_close_to_the_token_and_not_the_fixed_eight_kilobytes()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Test TSA", timestamping: true);
        var tsa = new InProcessAuthority(tsaCertificate, HalfPast);
        var document = Open(Sheets(1));
        var prepared = Prepared(document.PrepareSignature(X509CertificateLoader.LoadCertificate(signer.RawData),
            new PdfSignatureOptions { Timestamp = tsa, MeasureTimestampRoom = true }));
        var unstamped = Prepared(Open(Sheets(1)).PrepareSignature(X509CertificateLoader.LoadCertificate(signer.RawData)));

        Assert.InRange(prepared.Room - unstamped.Room, 1024, 8 * 1024 - 1);
    }

    [Fact]
    public void A_visible_signature_shows_its_image_beside_text_in_several_scripts()
    {
        using var red = new PixelBuffer(40, 40);
        for (var i = 0; i < red.Pixels.Length; i += 4)
            (red.Pixels[i], red.Pixels[i + 1], red.Pixels[i + 2], red.Pixels[i + 3]) = (255, 0, 0, 255);
        using var png = new MemoryStream();
        PngEncoder.Write(red, png);

        using var certificate = Rsa();
        var box = new PdfRectangle(72, 600, 372, 680);
        var document = Open(Sheets(1));
        Signed(document.Sign(certificate, new PdfSignatureOptions
        {
            Bounds = box, AppearanceImage = png.ToArray(), AppearanceText = "Firmato — Подписано — Υπογράφηκε",
        }));
        var signed = Ok(document.SaveIncremental());
        Assert.True(Assert.Single(Ok(Open(signed).ReadSignatures())).IsValid);

        // The image on the left of the box, at the box's height less the border; the text to its right.
        using var drawn = Ok(Open(signed).RenderPage(1, new PdfPageRenderOptions { Annotations = true }));
        var row = drawn.Row((int)(drawn.Height - (box.Bottom + box.Height / 2)));
        var left = (int)box.Left + 10;
        Assert.Equal((255, 0, 0), (row[left * 4], row[left * 4 + 1], row[left * 4 + 2]));
        var right = (int)box.Right - 10;
        Assert.NotEqual((255, 0, 0), (row[right * 4], row[right * 4 + 1], row[right * 4 + 2]));

        var flat = Open(signed);
        Ok(flat.FlattenFields());
        var text = PageTexts(Ok(flat.Save()))[0];
        Assert.Contains("Подписано", text, StringComparison.Ordinal);
        Assert.Contains("Υπογράφηκε", text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_appearance_image_that_is_not_a_png_or_a_jpeg_is_an_argument_error()
    {
        using var certificate = Rsa();
        var document = Open(Sheets(1));
        Assert.Throws<ArgumentException>(() => document.Sign(certificate, new PdfSignatureOptions
        {
            Bounds = new PdfRectangle(72, 72, 272, 132), AppearanceImage = "not an image"u8.ToArray(),
        }));
    }
}
