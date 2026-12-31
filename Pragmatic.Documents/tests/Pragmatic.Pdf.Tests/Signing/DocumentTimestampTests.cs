using System.Text;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.LongTermPki;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Document time-stamps (PAdES B-LTA): an RFC 3161 token over the file as it stands, validation data included, which proves
///     that data existed then; another one later, over the data for the first, carries the proof on past its authority's life.
/// </summary>
public class DocumentTimestampTests
{
    private static readonly DateTimeOffset Later = Noon.AddDays(10);

    [Fact]
    public void A_document_time_stamp_covers_the_whole_file_and_reads_as_one()
    {
        var document = Stamped();
        Signed(document.AddValidationData(Supplied));

        Signed(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later)));

        var signatures = Ok(Open(Ok(document.SaveIncremental())).ReadSignatures());
        Assert.Equal(2, signatures.Count);
        var stamp = signatures.Single(s => s.IsDocumentTimestamp);
        Assert.Equal("ETSI.RFC3161", stamp.SubFilter);
        Assert.Equal("DocumentTimestamp1", stamp.FieldName);
        Assert.True(stamp.CoversWholeDocument);
        Assert.True(stamp.IsValid, stamp.Problem);
        Assert.Equal(Tsa.Thumbprint, stamp.Signer!.Thumbprint);
        Assert.Equal(Later, stamp.Timestamp!.Time);
        var signature = signatures.Single(s => !s.IsDocumentTimestamp);
        Assert.True(signature.IsValid, signature.Problem);
        Assert.False(signature.CoversWholeDocument);
    }

    [Fact]
    public void The_time_stamp_is_a_change_every_certification_permits()
    {
        var document = Stamped(PdfCertification.NoChanges);
        Signed(document.AddValidationData(Supplied));

        Signed(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later)));

        var signature = Ok(Open(Ok(document.SaveIncremental())).ReadSignatures()).Single(s => !s.IsDocumentTimestamp);
        var change = Assert.Single(signature.Changes);
        Assert.Equal(PdfChangeKind.TimestampAdded, change.Kind);
        Assert.True(change.Permitted);
        Assert.True(signature.ChangesPermitted);
    }

    [Fact]
    public void A_byte_changed_under_the_time_stamp_breaks_it()
    {
        var document = Stamped();
        Signed(document.AddValidationData(Supplied));
        Signed(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later)));
        var file = Ok(document.SaveIncremental());

        // A byte of the time-stamp's own dictionary, written plain and covered by its range: the filter's name.
        var at = Encoding.Latin1.GetString(file).LastIndexOf("Adobe.PPKLite", StringComparison.Ordinal);
        Assert.True(at > 0);
        file[at] = (byte)'X';

        var stamp = Ok(Open(file).ReadSignatures()).Single(s => s.IsDocumentTimestamp);
        Assert.False(stamp.DigestMatches);
        Assert.NotNull(stamp.Problem);
    }

    [Fact]
    public void Re_time_stamping_adds_the_data_for_the_last_time_stamp_and_a_new_token_over_it()
    {
        var document = Stamped();
        Signed(document.AddValidationData(Supplied));
        Signed(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later)));

        Signed(document.AddValidationData(Supplied));
        Signed(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later.AddDays(1))));

        var file = Ok(document.SaveIncremental());
        var signatures = Ok(Open(file).ReadSignatures(Roots));
        Assert.Equal(["Signature1", "DocumentTimestamp1", "DocumentTimestamp2"], signatures.Select(s => s.FieldName));
        Assert.All(signatures, s => Assert.True(s.IsValid, s.Problem));
        Assert.True(signatures[2].CoversWholeDocument);
        Assert.True(Holds(file, "/" + VriKey(file, 1)), "the DSS has no VRI entry for the first time-stamp");
        Assert.True(signatures[0].Trust!.IsTrusted, signatures[0].Trust!.Problem);
    }

    [Fact]
    public void An_authority_that_refuses_leaves_the_document_as_it_was()
    {
        var document = Stamped();
        var before = Ok(document.SaveIncremental());

        var error = Refused(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later) { Refuse = true }));

        Assert.Equal(PdfSignatureFailure.TimestampFailed, error.Failure);
        Assert.Equal(before, Ok(document.SaveIncremental()));
    }

    [Fact]
    public void A_token_larger_than_its_room_is_refused_and_a_measured_room_takes_it()
    {
        var document = Stamped();
        var large = new InProcessAuthority(Tsa, Later) { Padding = 9000 };

        var error = Refused(document.AddDocumentTimestamp(large));
        Signed(document.AddDocumentTimestamp(large, new PdfDocumentTimestampOptions { MeasureTimestampRoom = true }));

        Assert.Equal(PdfSignatureFailure.TimestampFailed, error.Failure);
        Assert.True(Ok(Open(Ok(document.SaveIncremental())).ReadSignatures()).Single(s => s.IsDocumentTimestamp).IsValid);
    }

    [Fact]
    public void A_field_name_that_is_taken_is_refused()
    {
        var document = Stamped();

        var error = Refused(document.AddDocumentTimestamp(new InProcessAuthority(Tsa, Later), new PdfDocumentTimestampOptions { FieldName = "Signature1" }));

        Assert.Equal(PdfSignatureFailure.AlreadySigned, error.Failure);
    }
}
