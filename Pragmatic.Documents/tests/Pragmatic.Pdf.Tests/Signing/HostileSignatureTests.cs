using System.Text;
using Pragmatic.Pdf.Tests.Opening;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Signing.SignatureFiles;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Signatures a hostile file can carry: a byte range past the end of the file, a signature value that is not a CMS; and
///     mutations of a signed, time-stamped file, each read and signed again through the public API with a result or a typed
///     error, never an exception or a hang.
/// </summary>
public class HostileSignatureTests
{
    private static byte[] SignedFile()
    {
        using var signer = Rsa("CN=Signer");
        using var tsaCertificate = Rsa("CN=Test TSA", timestamping: true);
        var document = Open(Sheets(1));
        Signed(document.Sign(signer, new PdfSignatureOptions
        {
            Bounds = new PdfRectangle(72, 600, 300, 640), Timestamp = new InProcessAuthority(tsaCertificate, Noon),
        }));
        return Ok(document.SaveIncremental());
    }

    [Theory]
    [InlineData(1)] // one byte past the end: a number, but not one the file has
    [InlineData(9_000_000_000)] // past what an offset in a file this library opens can be
    public void A_byte_range_past_the_end_of_the_file_is_a_problem_not_a_crash(long beyond)
    {
        var signed = SignedFile();
        var range = ByteRange(signed);
        var stated = Encoding.ASCII.GetBytes($"{range[3]:D10}");
        var at = signed.AsSpan().IndexOf(stated);
        Assert.True(at > 0, "the byte range is not written as the signer padded it");
        var past = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes($"{range[3] + beyond:D10}").CopyTo(past, at);

        var signature = Assert.Single(Ok(Open(past).ReadSignatures()));
        Assert.False(signature.IsValid);
        Assert.False(signature.CoversWholeDocument);
        Assert.NotNull(signature.Problem);
    }

    [Theory]
    [InlineData(40)] // inside the trailer
    [InlineData(200)] // inside the update's objects
    public void A_byte_range_ending_inside_the_update_is_judged_not_a_crash(long shorter)
    {
        var signed = SignedFile();
        var range = ByteRange(signed);
        var at = signed.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"{range[3]:D10}"));
        var cut = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes($"{range[3] - shorter:D10}").CopyTo(cut, at);

        // No revision ends where the range now does: what is there is read, or found unreadable, and either way the result
        // says the signature does not hold and something after it is not permitted.
        var signature = Assert.Single(Ok(Open(cut).ReadSignatures()));
        Assert.False(signature.IsValid);
        Assert.False(signature.CoversWholeDocument);
        var change = Assert.Single(signature.Changes);
        Assert.Equal((PdfChangeKind.DocumentChanged, false), (change.Kind, change.Permitted));
    }

    [Fact]
    public void A_signature_value_that_is_not_a_cms_is_a_problem_not_a_crash()
    {
        var signed = SignedFile();
        var range = ByteRange(signed);
        var garbage = (byte[])signed.Clone();
        garbage.AsSpan((int)range[1] + 1, 16).Fill((byte)'F');

        var signature = Assert.Single(Ok(Open(garbage).ReadSignatures()));
        Assert.False(signature.IsValid);
        Assert.Null(signature.Signer);
        Assert.NotNull(signature.Problem);
    }

    [Fact]
    public async Task Mutated_signed_files_are_read_and_signed_or_refused_with_a_typed_error()
    {
        var original = SignedFile();
        using var signer = Rsa("CN=Second");
        var random = new Random(20261228);
        var withSignatures = 0;
        for (var round = 0; round < 200; round++)
        {
            var mutated = HostileFileTests.Mutate(original, round, random);
            var task = Task.Run(() => ReadAndSign(mutated, signer));
            var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.True(ReferenceEquals(finished, task), $"round {round} ({round % 4}) hung");
            if (await task)
                withSignatures++;
        }

        Assert.True(withSignatures > 0, "no mutated file gave its signature: the verification was never reached");
    }

    /// <summary>Reading and signing through the public API, which return a result or a typed error: an exception fails the round.</summary>
    private static bool ReadAndSign(byte[] mutated, System.Security.Cryptography.X509Certificates.X509Certificate2 signer)
    {
        var opened = PdfDocument.Open(mutated);
        if (opened.IsFailure)
            return false;
        var document = opened.Value;
        var read = document.ReadSignatures();
        if (document.CanSaveIncrementally && document.PageCount > 0)
            _ = document.Sign(signer, new PdfSignatureOptions { FieldName = "Second" });
        return read.TryGetValue(out var signatures) && signatures.Count > 0;
    }
}
