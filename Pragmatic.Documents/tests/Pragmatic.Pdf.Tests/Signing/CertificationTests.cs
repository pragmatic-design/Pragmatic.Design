using System.Text;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Certification (DocMDP) and field locks (FieldMDP): the structures the standard names written into the file, a document
///     certified twice or signed against its certification refused, and every change made after a signature classified against
///     the permissions in force, permitted or forbidden.
/// </summary>
public class CertificationTests
{
    [Fact]
    public void A_level_2_certification_lets_a_form_fill_through_and_reports_an_added_page_as_forbidden()
    {
        var certified = Certified(PdfCertification.FormFilling);

        var signature = Assert.Single(Ok(Open(certified).ReadSignatures()));
        Assert.Equal(PdfCertification.FormFilling, signature.Certification);
        Assert.Empty(signature.Changes);

        // The structures of ISO 32000-1 §12.8.2.2, read with the test's own patterns: the catalog's /Perms points at the
        // signature, whose reference names the DocMDP transform at level 2.
        var text = Encoding.Latin1.GetString(certified);
        Assert.Matches(@"/Perms\s*<<\s*/DocMDP\s+\d+ 0 R", text);
        Assert.Matches(@"/TransformMethod\s*/DocMDP\s*/TransformParams\s*<<[^>]*/P 2", text);

        var filled = Open(certified);
        Assert.True(filled.FillFields(new Dictionary<string, string?> { ["city"] = "Milan" }).IsSuccess);
        var afterFill = Assert.Single(Ok(Open(Ok(filled.SaveIncremental())).ReadSignatures()));
        Assert.True(afterFill.IsValid, afterFill.Problem);
        var fill = Assert.Single(afterFill.Changes);
        Assert.Equal((PdfChangeKind.FieldFilled, "city", true), (fill.Kind, fill.Subject, fill.Permitted));
        Assert.True(afterFill.ChangesPermitted);

        var grown = Open(certified);
        grown.DuplicatePage(1);
        var afterPage = Assert.Single(Ok(Open(Ok(grown.SaveIncremental())).ReadSignatures()));
        Assert.True(afterPage.IsValid, afterPage.Problem);
        Assert.Contains(afterPage.Changes, c => c is { Kind: PdfChangeKind.PageAdded, Permitted: false });
        Assert.False(afterPage.ChangesPermitted);
    }

    [Theory]
    [InlineData(PdfCertification.FormFilling)]
    [InlineData(PdfCertification.FormFillingAndAnnotations)]
    public void A_later_approval_signature_is_a_permitted_change_from_level_2(PdfCertification level)
    {
        var document = Open(Certified(level));
        using var approver = Rsa("CN=Approver");
        Signed(document.Sign(approver, new PdfSignatureOptions { FieldName = "approver" }));
        var signatures = Ok(Open(Ok(document.SaveIncremental())).ReadSignatures());

        Assert.Equal(2, signatures.Count);
        var certification = signatures.Single(s => s.FieldName == "author");
        var change = Assert.Single(certification.Changes);
        Assert.Equal((PdfChangeKind.SignatureAdded, "approver", true), (change.Kind, change.Subject, change.Permitted));
        var approval = signatures.Single(s => s.FieldName == "approver");
        Assert.Null(approval.Certification);
        Assert.True(approval.CoversWholeDocument);
        Assert.Empty(approval.Changes);
    }

    [Theory]
    [InlineData(PdfCertification.FormFilling, false)]
    [InlineData(PdfCertification.FormFillingAndAnnotations, true)]
    public void A_note_added_after_certification_is_permitted_at_level_3_only(PdfCertification level, bool permitted)
    {
        var document = Open(Certified(level));
        Ok(document.AddAnnotations([new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(72, 700, 92, 720), Contents = "Looks right" }]));
        var signature = Assert.Single(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures()));

        var change = Assert.Single(signature.Changes);
        Assert.Equal((PdfChangeKind.AnnotationAdded, permitted), (change.Kind, change.Permitted));
    }

    [Fact]
    public void Any_change_after_a_level_1_certification_is_forbidden_and_signing_it_again_is_refused()
    {
        var certified = Certified(PdfCertification.NoChanges);

        var filled = Open(certified);
        Assert.True(filled.FillFields(new Dictionary<string, string?> { ["city"] = "Milan" }).IsSuccess);
        var signature = Assert.Single(Ok(Open(Ok(filled.SaveIncremental())).ReadSignatures()));
        Assert.Equal(PdfCertification.NoChanges, signature.Certification);
        var change = Assert.Single(signature.Changes);
        Assert.Equal((PdfChangeKind.FieldFilled, false), (change.Kind, change.Permitted));

        var document = Open(certified);
        using var approver = Rsa("CN=Approver");
        var error = Refused(document.Sign(approver, new PdfSignatureOptions { FieldName = "approver" }));
        Assert.Equal(PdfSignatureFailure.ChangesNotPermitted, error.Failure);
        Assert.Equal(certified, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void Certifying_a_document_already_certified_or_signed_is_refused()
    {
        using var other = Rsa("CN=Second Author");
        var original = Certified(PdfCertification.FormFillingAndAnnotations);
        var certified = Open(original);
        var twice = Refused(certified.Sign(other, new PdfSignatureOptions { FieldName = "approver", Certification = PdfCertification.FormFilling }));
        Assert.Equal(PdfSignatureFailure.CertificationRefused, twice.Failure);
        Assert.Equal(original, Ok(certified.SaveIncremental()));

        var approved = Open(Form());
        using var approver = Rsa("CN=Approver");
        Signed(approved.Sign(approver, new PdfSignatureOptions { FieldName = "approver" }));
        var signedFirst = Open(Ok(approved.SaveIncremental()));
        var late = Refused(signedFirst.Sign(other, new PdfSignatureOptions { FieldName = "author", Certification = PdfCertification.FormFilling }));
        Assert.Equal(PdfSignatureFailure.CertificationRefused, late.Failure);
        Assert.Equal("PDF_SIGNATURE_CERTIFICATION_REFUSED", late.Code);
    }

    [Fact]
    public void A_page_rotated_or_removed_after_certification_is_a_forbidden_page_change()
    {
        var certified = Certified(PdfCertification.FormFillingAndAnnotations);

        var rotated = Open(certified);
        rotated.RotatePages(90, [2]);
        var afterRotate = Assert.Single(Ok(Open(Ok(rotated.SaveIncremental())).ReadSignatures()));
        var change = Assert.Single(afterRotate.Changes);
        Assert.Equal((PdfChangeKind.PageChanged, "page 2", false), (change.Kind, change.Subject, change.Permitted));

        var shorter = Open(certified);
        shorter.DeletePages([2]);
        var afterDelete = Assert.Single(Ok(Open(Ok(shorter.SaveIncremental())).ReadSignatures()));
        Assert.Contains(afterDelete.Changes, c => c is { Kind: PdfChangeKind.PageRemoved, Permitted: false });
    }

    [Fact]
    public void A_field_lock_forbids_a_change_to_a_locked_field_and_lets_another_through()
    {
        var document = Open(Form());
        using var approver = Rsa("CN=Approver");
        Signed(document.Sign(approver, new PdfSignatureOptions { FieldName = "approver", FieldLock = PdfFieldLock.Only("city") }));
        var locked = Ok(document.SaveIncremental());

        var signature = Assert.Single(Ok(Open(locked).ReadSignatures()));
        Assert.Null(signature.Certification);
        Assert.Equal(PdfFieldLockAction.Include, signature.FieldLock!.Action);
        Assert.Equal(["city"], signature.FieldLock.Fields);
        var text = Encoding.Latin1.GetString(locked);
        // The writer puts strings in hex: "city" is <63697479>.
        Assert.Matches(@"/Lock\s*<<\s*/Type\s*/SigFieldLock\s*/Action\s*/Include\s*/Fields\s*\[\s*<63697479>\s*\]", text);
        Assert.Matches(@"/TransformMethod\s*/FieldMDP", text);

        var city = Open(locked);
        Assert.True(city.FillFields(new Dictionary<string, string?> { ["city"] = "Rome" }).IsSuccess);
        var afterCity = Assert.Single(Ok(Open(Ok(city.SaveIncremental())).ReadSignatures()));
        var forbidden = Assert.Single(afterCity.Changes);
        Assert.Equal((PdfChangeKind.FieldFilled, "city", false), (forbidden.Kind, forbidden.Subject, forbidden.Permitted));

        var zip = Open(locked);
        Assert.True(zip.FillFields(new Dictionary<string, string?> { ["zip"] = "20121" }).IsSuccess);
        var afterZip = Assert.Single(Ok(Open(Ok(zip.SaveIncremental())).ReadSignatures()));
        var permitted = Assert.Single(afterZip.Changes);
        Assert.Equal((PdfChangeKind.FieldFilled, "zip", true), (permitted.Kind, permitted.Subject, permitted.Permitted));
    }

    [Fact]
    public void A_lock_on_every_field_but_one_lets_only_that_one_change()
    {
        var document = Open(Form());
        using var approver = Rsa("CN=Approver");
        Signed(document.Sign(approver, new PdfSignatureOptions { FieldName = "approver", FieldLock = PdfFieldLock.AllExcept("zip") }));
        var locked = Ok(document.SaveIncremental());

        var filled = Open(locked);
        Assert.True(filled.FillFields(new Dictionary<string, string?> { ["city"] = "Rome", ["zip"] = "00100" }).IsSuccess);
        var signature = Assert.Single(Ok(Open(Ok(filled.SaveIncremental())).ReadSignatures()));
        Assert.Equal(PdfFieldLockAction.Exclude, signature.FieldLock!.Action);
        Assert.Equal([("city", false), ("zip", true)], signature.Changes.Select(c => (c.Subject, c.Permitted)).OrderBy(c => c.Subject));
    }

    [Fact]
    public void Changes_after_an_approval_signature_without_permissions_are_reported_and_permitted()
    {
        var document = Open(Form());
        using var approver = Rsa("CN=Approver");
        Signed(document.Sign(approver, new PdfSignatureOptions { FieldName = "approver" }));
        var grown = Open(Ok(document.SaveIncremental()));
        grown.DuplicatePage(1);

        var signature = Assert.Single(Ok(Open(Ok(grown.SaveIncremental())).ReadSignatures()));
        Assert.Contains(signature.Changes, c => c is { Kind: PdfChangeKind.PageAdded, Permitted: true });
        Assert.True(signature.ChangesPermitted);
    }

    [Fact]
    public void An_encrypted_file_certified_and_filled_reads_its_signed_revision_with_the_password()
    {
        var document = Open(Pragmatic.Pdf.Tests.Reading.ReaderTests.Bytes("sample-aes-256-user.pdf"), "secret");
        Assert.True(document.AddFields([new PdfFieldDefinition { Name = "note", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 72, 300, 96) }]).IsSuccess);
        using var author = Rsa("CN=Author");
        Signed(document.Sign(author, new PdfSignatureOptions { Certification = PdfCertification.FormFilling }));
        var filled = Open(Ok(document.SaveIncremental()), "secret");
        Assert.True(filled.FillFields(new Dictionary<string, string?> { ["note"] = "Approved" }).IsSuccess);

        var signature = Assert.Single(Ok(Open(Ok(filled.SaveIncremental()), "secret").ReadSignatures()));
        Assert.True(signature.IsValid, signature.Problem);
        var change = Assert.Single(signature.Changes);
        Assert.Equal((PdfChangeKind.FieldFilled, "note", true), (change.Kind, change.Subject, change.Permitted));
    }

    /// <summary>Two pages with a text field, a second text field and two empty signature fields.</summary>
    private static byte[] Form()
    {
        var document = Open(Sheets(2));
        Assert.True(document.AddFields([
            new PdfFieldDefinition { Name = "city", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 400, 300, 424) },
            new PdfFieldDefinition { Name = "zip", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 360, 300, 384) },
            new PdfFieldDefinition { Name = "author", Type = PdfFieldType.Signature, Page = 1, Bounds = new PdfRectangle(72, 500, 300, 560) },
            new PdfFieldDefinition { Name = "approver", Type = PdfFieldType.Signature, Page = 2, Bounds = new PdfRectangle(72, 500, 300, 560) },
        ]).IsSuccess);
        return Ok(document.Save());
    }

    /// <summary>The form certified by its author in the field <c>author</c>.</summary>
    private static byte[] Certified(PdfCertification level)
    {
        var document = Open(Form());
        using var author = Rsa("CN=Author");
        Signed(document.Sign(author, new PdfSignatureOptions { FieldName = "author", Certification = level, SigningTime = Noon }));
        return Ok(document.SaveIncremental());
    }
}
