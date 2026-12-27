using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Tests.Reading;

namespace Pragmatic.Pdf.Tests.Opening;

/// <summary>
///     The <see cref="PdfReadLimits" /> as a contract: a file past each one is refused with a typed error naming it, a file
///     within it opens, and four hundred mutations of a real file open or are refused, and give their text and images or a typed error, never throw or hang.
/// </summary>
public class HostileFileTests
{
    private static PdfOpenError Refused(byte[] bytes, PdfReadLimits limits)
    {
        var opened = PdfDocument.Open(bytes, new PdfOpenOptions { Limits = limits });
        Assert.True(opened.IsFailure, "the file opened");
        Assert.Equal(PdfOpenFailure.LimitExceeded, opened.Error.Failure);
        Assert.Equal("PDF_LIMIT_EXCEEDED", opened.Error.Code);
        return opened.Error;
    }

    private static void Opens(byte[] bytes, PdfReadLimits limits)
    {
        var opened = PdfDocument.Open(bytes, new PdfOpenOptions { Limits = limits });
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Reason : null);
    }

    [Fact]
    public void A_file_larger_than_the_limit_is_refused_and_one_its_size_opens()
    {
        var bytes = ReaderTests.Bytes("sample-managed.pdf");

        Assert.Equal(PdfReadLimit.FileSize, Refused(bytes, new PdfReadLimits { MaxFileSize = bytes.Length - 1 }).Limit);
        Opens(bytes, new PdfReadLimits { MaxFileSize = bytes.Length });
    }

    [Fact]
    public async Task A_stream_past_the_limit_is_refused_before_it_is_read_to_the_end()
    {
        var bytes = new byte[4 * 1024 * 1024];
        var options = new PdfOpenOptions { Limits = new PdfReadLimits { MaxFileSize = 256 * 1024 } };

        using var seekable = new MemoryStream(bytes);
        Assert.Equal(PdfReadLimit.FileSize, PdfDocument.Open(seekable, options).Error.Limit);
        Assert.Equal(0, seekable.Position); // said its length: refused before a byte was read

        var forward = new ForwardOnlyReadStream(bytes);
        Assert.Equal(PdfReadLimit.FileSize, PdfDocument.Open(forward, options).Error.Limit);
        Assert.True(forward.BytesRead < 512 * 1024, $"{forward.BytesRead} bytes read");

        var forwardAsync = new ForwardOnlyReadStream(bytes);
        var opened = await PdfDocument.OpenAsync(forwardAsync, options);
        Assert.Equal(PdfReadLimit.FileSize, opened.Error.Limit);
        Assert.True(forwardAsync.BytesRead < 512 * 1024, $"{forwardAsync.BytesRead} bytes read");
    }

    [Fact]
    public void Objects_nested_deeper_than_the_limit_are_refused_and_the_default_is_256()
    {
        var deep = TestFiles.Write(info: new PdfDictionary().Set("Deep", TestFiles.Nested(10)));

        Assert.Equal(PdfReadLimit.ObjectDepth, Refused(deep, new PdfReadLimits { MaxObjectDepth = 5 }).Limit);
        Opens(deep, new PdfReadLimits { MaxObjectDepth = 20 });

        var deeper = TestFiles.Write(info: new PdfDictionary().Set("Deep", TestFiles.Nested(300)));
        Assert.Equal(PdfReadLimit.ObjectDepth, Refused(deeper, PdfReadLimits.Default).Limit);
    }

    [Fact]
    public void A_stream_longer_than_the_limit_is_refused()
    {
        // The cross-reference data of this file is a stream: read at open.
        var bytes = ReaderTests.Bytes("sample-objstm.pdf");

        Assert.Equal(PdfReadLimit.StreamLength, Refused(bytes, new PdfReadLimits { MaxStreamLength = 16 }).Limit);
        Opens(bytes, PdfReadLimits.Default);
    }

    [Fact]
    public void A_stream_that_decodes_past_the_limit_is_refused_while_it_decodes()
    {
        // Four MiB of XMP that Flate keeps in a few kilobytes: a small decompression bomb, read at open.
        var packet = Encoding.UTF8.GetBytes(new string('x', 4 * 1024 * 1024));
        var bytes = TestFiles.Write(document: writer =>
            writer.Catalog.Set("Metadata", writer.File.WriteStream(new PdfDictionary().Set("Type", "Metadata").Set("Subtype", "XML"), packet)));
        Assert.True(bytes.Length < 64 * 1024, $"the file is {bytes.Length} bytes");

        var refused = Refused(bytes, new PdfReadLimits { MaxDecodedLength = 1024 * 1024 });
        Assert.Equal(PdfReadLimit.DecodedLength, refused.Limit);
        Assert.Contains("1048576", refused.Reason, StringComparison.Ordinal);
        Opens(bytes, new PdfReadLimits { MaxDecodedLength = packet.Length });
    }

    [Fact]
    public void A_page_tree_with_more_pages_than_the_limit_is_refused()
    {
        var bytes = ReaderTests.Bytes("sample-managed.pdf"); // four pages

        Assert.Equal(PdfReadLimit.PageCount, Refused(bytes, new PdfReadLimits { MaxPageCount = 3 }).Limit);
        Opens(bytes, new PdfReadLimits { MaxPageCount = 4 });
    }

    [Fact]
    public void An_open_that_takes_longer_than_the_timeout_is_refused()
    {
        var bytes = ReaderTests.Bytes("sample-managed.pdf");

        var refused = Refused(bytes, new PdfReadLimits { Timeout = TimeSpan.Zero });
        Assert.Equal(PdfReadLimit.Time, refused.Limit);
        var extensions = new Dictionary<string, object?>();
        refused.WriteExtensions(extensions);
        Assert.Equal("Time", extensions["limit"]);
        Opens(bytes, new PdfReadLimits { Timeout = Timeout.InfiniteTimeSpan });
    }

    [Fact]
    public void A_limit_out_of_range_is_a_programmer_error()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfReadLimits { MaxPageCount = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfReadLimits { MaxDecodedLength = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfReadLimits { Timeout = TimeSpan.FromSeconds(-1) });
        Assert.Throws<ArgumentNullException>(() => new PdfOpenOptions { Limits = null! });
    }

    [Fact]
    public async Task Mutated_files_open_or_are_refused_with_a_typed_error_and_never_hang()
    {
        var original = ReaderTests.Bytes("sample-managed.pdf");
        var random = new Random(20261018);
        var opened = 0;
        var refused = 0;
        for (var round = 0; round < 400; round++)
        {
            var mutated = Mutate(original, round, random);
            var task = Task.Run(() => OpenAndReadEveryPage(mutated));
            var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.True(ReferenceEquals(finished, task), $"round {round} ({round % 4}) hung");
            if (await task)
                opened++;
            else
                refused++;
        }

        Assert.True(opened > 0, "no mutated file opened at all");
        Assert.True(refused > 0, "no mutated file was refused: the mutations did not reach the reader");
    }

    internal static byte[] Mutate(byte[] original, int round, Random random)
    {
        var mutated = (byte[])original.Clone();
        switch (round % 4)
        {
            case 0: // flip bytes
                for (var k = 0; k < 1 + round % 20; k++)
                    mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
                return mutated;
            case 1: // truncate
                return mutated[..random.Next(16, mutated.Length)];
            case 2: // cut a chunk out
                var at = random.Next(mutated.Length);
                var length = random.Next(1, Math.Min(2000, mutated.Length - at));
                return [.. mutated[..at], .. mutated[(at + length)..]];
            default: // overwrite a run with junk
                var start = random.Next(mutated.Length);
                for (var k = start; k < Math.Min(mutated.Length, start + 64); k++)
                    mutated[k] = (byte)'x';
                return mutated;
        }
    }

    /// <summary>
    ///     Opens through the public API, which must not throw; then decodes every page's content within the same limits, and
    ///     extracts the text and the images, each image converted.
    /// </summary>
    private static bool OpenAndReadEveryPage(byte[] mutated)
    {
        var opened = PdfDocument.Open(mutated);
        if (opened.IsFailure)
            return false;

        var reader = opened.Value.Reader;
        reader.Budget.BeginOperation();
        try
        {
            foreach (var page in reader.Pages)
            {
                var failure = Record.Exception(() => (reader.Resolve(page.Dictionary["Contents"]) as PdfStream)?.Decode());
                Assert.True(failure is null or PdfReadException or PdfLimitException, failure?.ToString());
            }
        }
        finally
        {
            reader.Budget.EndOperation();
        }

        // The extraction goes through the public API, which returns what it read or a typed error: an exception fails the round.
        _ = opened.Value.ExtractText();
        if (opened.Value.ExtractImages().TryGetValue(out var images))
        {
            foreach (var image in images)
                _ = image.ToPng();
        }

        return true;
    }
}
