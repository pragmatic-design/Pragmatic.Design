using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.LongTermPki;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Long-term validation data (PAdES B-LT): the certificates of each signature's chain and their revocation data stored in
///     the document's DSS, with a VRI entry per signature, so the signature can be judged once the responders are gone.
/// </summary>
public class ValidationDataTests
{
    [Fact]
    public void Validation_data_given_lands_in_the_dss_and_verification_trusts_the_signer_from_it_alone()
    {
        var document = Stamped();

        Signed(document.AddValidationData(Supplied));
        var file = Ok(document.SaveIncremental());

        Assert.True(Holds(file, "/DSS"), "the file has no DSS");
        Assert.True(Holds(file, "/" + VriKey(file)), "the DSS has no VRI entry for the signature");
        var signature = Assert.Single(Ok(Open(file).ReadSignatures(Roots)));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.Equal(PdfRevocationStatus.Good, signature.Trust!.Revocation);
        Assert.True(signature.Trust.IsTrusted, signature.Trust.Problem);
    }

    [Fact]
    public void A_revocation_the_dss_lists_before_the_time_stamp_revokes_the_signer()
    {
        var document = Stamped();

        Signed(document.AddValidationData(Supplied with { Crls = [RootCrl((Signer, Noon.AddHours(-1)))] }));

        var trust = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures(Roots))).Trust!;
        Assert.Equal(PdfRevocationStatus.Revoked, trust.Revocation);
    }

    [Fact]
    public void Adding_validation_data_leaves_the_signature_intact_and_is_no_change_even_under_a_certification_that_permits_none()
    {
        var document = Stamped(PdfCertification.NoChanges);

        Signed(document.AddValidationData(Supplied));

        var signature = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        Assert.False(signature.CoversWholeDocument);
        Assert.Empty(signature.Changes);
    }

    [Fact]
    public void A_certificate_with_no_revocation_data_is_refused_and_the_document_is_left_as_it_was()
    {
        var document = Stamped();
        var before = Ok(document.SaveIncremental());

        var error = Refused(document.AddValidationData(new PdfValidationDataOptions { Certificates = [Root] }));

        Assert.Equal(PdfSignatureFailure.ValidationDataMissing, error.Failure);
        Assert.Equal("Signature1", error.Field);
        Assert.Contains("Long Term Signer", error.Reason, StringComparison.Ordinal);
        Assert.Equal(before, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void A_chain_whose_root_is_not_given_is_refused()
    {
        var document = Stamped();

        var error = Refused(document.AddValidationData(new PdfValidationDataOptions { Crls = [RootCrl()] }));

        Assert.Equal(PdfSignatureFailure.ValidationDataMissing, error.Failure);
        Assert.Contains("Long Term Root CA", error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_data_is_fetched_from_the_responder_each_certificate_names()
    {
        var document = Stamped();
        var source = new TestRevocationSource(Root, Noon.AddHours(1), Signer, Tsa);

        Signed(document.AddValidationData(new PdfValidationDataOptions { Certificates = [Root], Source = source }));

        Assert.Equal(["OCSP " + Responder.AbsoluteUri, "OCSP " + Responder.AbsoluteUri], source.Calls);
        var trust = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures(Roots))).Trust!;
        Assert.True(trust.IsTrusted, trust.Problem);
    }

    [Fact]
    public void When_the_responder_fails_the_list_at_the_distribution_point_is_fetched()
    {
        var document = Stamped();
        var source = new TestRevocationSource(Root, Noon.AddHours(1), Signer, Tsa) { OcspUnreachable = true }.Publishing(ListAt, RootCrl());

        Signed(document.AddValidationData(new PdfValidationDataOptions { Certificates = [Root], Source = source }));

        Assert.Contains("CRL " + ListAt.AbsoluteUri, source.Calls);
        var trust = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures(Roots))).Trust!;
        Assert.True(trust.IsTrusted, trust.Problem);
    }

    [Fact]
    public void Data_given_is_not_fetched_again()
    {
        var document = Stamped();
        var source = new TestRevocationSource(Root, Noon.AddHours(1), Signer, Tsa);

        Signed(document.AddValidationData(Supplied with { Source = source }));

        Assert.Empty(source.Calls);
    }

    [Fact]
    public void Nothing_reachable_is_refused_with_why()
    {
        var document = Stamped();
        var source = new TestRevocationSource(Root, Noon.AddHours(1), Signer, Tsa) { OcspUnreachable = true };

        var error = Refused(document.AddValidationData(new PdfValidationDataOptions { Certificates = [Root], Source = source }));

        Assert.Equal(PdfSignatureFailure.ValidationDataMissing, error.Failure);
        Assert.Contains("No route to the responder", error.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Verification_fetches_what_the_file_lacks_only_when_asked()
    {
        var file = Ok(Stamped().SaveIncremental());
        var source = new TestRevocationSource(Root, Noon.AddHours(1), Signer, Tsa);

        var offline = Assert.Single(Ok(Open(file).ReadSignatures(Roots))).Trust!;
        var online = Assert.Single(Ok(Open(file).ReadSignatures(Roots with { RevocationSource = source }))).Trust!;

        Assert.Equal(PdfRevocationStatus.Unknown, offline.Revocation);
        Assert.Equal(PdfRevocationStatus.Good, online.Revocation);
        Assert.Contains("OCSP " + Responder.AbsoluteUri, source.Calls);
    }
}
