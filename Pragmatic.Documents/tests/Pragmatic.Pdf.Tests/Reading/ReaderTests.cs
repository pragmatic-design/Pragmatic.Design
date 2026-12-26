using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Security;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Reading;

/// <summary>
///     The reader against files of every structure in the fixtures: the page count PdfPig finds, the
///     objects it resolves, encrypted files with and without a password, damaged files repaired, and
///     mutated files that must fail cleanly or open, never crash or hang.
/// </summary>
public class ReaderTests
{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    internal static byte[] Bytes(string name) => File.ReadAllBytes(Fixture(name));

    public static TheoryData<string> AllFixtures()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "*.pdf").Order())
            data.Add(Path.GetFileName(file));
        return data;
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_opens_with_the_page_count_pdfpig_finds(string name)
    {
        var bytes = Bytes(name);
        var password = name.EndsWith("-user.pdf", StringComparison.Ordinal) ? "secret" : null;
        var reader = PdfDocumentReader.Open(bytes, password);

        var expected = name.Contains("no-xref", StringComparison.Ordinal) || name.Contains("shifted", StringComparison.Ordinal)
            ? 4 // PdfPig's own repair is not the oracle here: the source has four pages
            : PdfPigPageCount(bytes, password);
        Assert.Equal(expected, reader.PageCount);
        Assert.All(reader.Pages, page => Assert.NotNull(page.Attribute("MediaBox")));
        Assert.All(reader.Pages, page => Assert.IsType<PdfArray>(reader.Resolve(page.Attribute("MediaBox"))));
    }

    private static int PdfPigPageCount(byte[] bytes, string? password)
    {
        using var document = PdfDocument.Open(bytes, new ParsingOptions { Password = password ?? "" });
        return document.NumberOfPages;
    }

    [Theory]
    [InlineData("sample-managed.pdf", false, false)]
    [InlineData("sample-objstm.pdf", false, false)]
    [InlineData("sample-rc4-40.pdf", true, false)]
    [InlineData("sample-rc4-128.pdf", true, false)]
    [InlineData("sample-aes-128.pdf", true, false)]
    [InlineData("sample-aes-256.pdf", true, false)]
    [InlineData("sample-aes-128-user.pdf", true, false)]
    [InlineData("sample-aes-256-user.pdf", true, false)]
    [InlineData("sample-incremental.pdf", false, false)]
    [InlineData("sample-shifted.pdf", false, true)]
    [InlineData("sample-no-xref.pdf", false, true)]
    [InlineData("sample-ascii.pdf", false, false)]
    public void The_showcase_in_every_form_gives_the_same_objects(string name, bool encrypted, bool repaired)
    {
        var reader = PdfDocumentReader.Open(Bytes(name), name.EndsWith("-user.pdf", StringComparison.Ordinal) ? "secret" : null);
        Assert.Equal(encrypted, reader.IsEncrypted);
        Assert.Equal(repaired, reader.WasRepaired);
        Assert.Equal(4, reader.PageCount);

        // The information dictionary decrypts to the same text.
        var title = reader.Get<PdfString>(reader.Info, "Title");
        Assert.NotNull(title);
        Assert.Equal("Showcase", Encoding.ASCII.GetString(title.Bytes.Span));

        // The first page's content decodes to the operators the engine wrote.
        var page = reader.Pages[0];
        var contents = reader.Resolve(page.Dictionary["Contents"]);
        var stream = contents as PdfStream ?? (contents is PdfArray array ? reader.Resolve(array[0]) as PdfStream : null);
        Assert.NotNull(stream);
        var text = Encoding.ASCII.GetString(stream.Decode().Span);
        Assert.Contains(" Tf", text, StringComparison.Ordinal);
        Assert.Contains("TJ", text, StringComparison.Ordinal);
        Assert.Null(stream.ImageFilter);

        // The outline is reachable and its first item points at a page of the document.
        var outlines = reader.Get<PdfDictionary>(reader.Catalog, "Outlines");
        Assert.NotNull(outlines);
        var first = reader.Get<PdfDictionary>(outlines, "First");
        Assert.NotNull(first);
        var destination = reader.Get<PdfArray>(first, "Dest");
        Assert.NotNull(destination);
        Assert.Contains(reader.Pages, p => p.Reference == ((PdfIndirect)destination[0]).Reference);
    }

    [Fact]
    public void A_wrong_password_is_refused_and_the_owner_password_opens_the_file()
    {
        Assert.Throws<PdfReadException>(() => PdfDocumentReader.Open(Bytes("sample-aes-256-user.pdf")));
        Assert.Throws<PdfReadException>(() => PdfDocumentReader.Open(Bytes("sample-aes-256-user.pdf"), "wrong"));
        Assert.Equal(4, PdfDocumentReader.Open(Bytes("sample-aes-256-user.pdf"), "owner").PageCount);
        Assert.Equal(4, PdfDocumentReader.Open(Bytes("sample-aes-128-user.pdf"), "owner").PageCount);
        Assert.Equal(4, PdfDocumentReader.Open(Bytes("sample-rc4-40.pdf"), "owner").PageCount);
    }

    [Fact]
    public void Not_a_pdf_fails_with_a_clear_message()
    {
        var error = Assert.Throws<PdfReadException>(() => PdfDocumentReader.Open(Encoding.ASCII.GetBytes("hello, this is not a document at all")));
        Assert.Contains("%PDF", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<</A 1/B [1 2.5 -3 .5 (str\\)ing) <414243> /Name#20x true null 4 0 R]>>", "A", 1.0)]
    [InlineData("<< /A 2 /B << /C 3 >> >>", "A", 2.0)]
    public void The_parser_reads_direct_objects(string source, string key, double value)
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(source), null);
        var position = 0;
        var dictionary = Assert.IsType<PdfDictionary>(parser.Parse(ref position));
        Assert.Equal(value, Assert.IsType<PdfNumber>(dictionary[key]).Value);
        if (dictionary["B"] is PdfArray array)
        {
            Assert.Equal(10, array.Count);
            Assert.Equal(new PdfReference(4), ((PdfIndirect)array[9]).Reference);
            Assert.Equal(2.5, ((PdfNumber)array[1]).Value);
            Assert.Equal(-3, ((PdfNumber)array[2]).Value);
            Assert.Equal(0.5, ((PdfNumber)array[3]).Value);
            Assert.Equal("str)ing", Encoding.ASCII.GetString(((PdfString)array[4]).Bytes.Span));
            Assert.Equal("ABC", Encoding.ASCII.GetString(((PdfString)array[5]).Bytes.Span));
            Assert.Equal("Name x", ((PdfName)array[6]).Value);
            Assert.True(((PdfBoolean)array[7]).Value);
            Assert.IsType<PdfNull>(array[8]);
            // "4 0 R" is one reference, not three tokens: it was the ninth item.
        }
    }

    [Fact]
    public void A_literal_string_s_escapes_and_a_reference_in_an_array_parse_as_one_item()
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("[(a\\nb\\101\\(c\\)) 12 0 R 7]"), null);
        var position = 0;
        var array = Assert.IsType<PdfArray>(parser.Parse(ref position));
        Assert.Equal(3, array.Count);
        Assert.Equal("a\nbA(c)", Encoding.ASCII.GetString(((PdfString)array[0]).Bytes.Span));
        Assert.Equal(new PdfReference(12), ((PdfIndirect)array[1]).Reference);
        Assert.Equal(7, ((PdfNumber)array[2]).Value);
    }

    [Fact]
    public void The_filters_round_trip()
    {
        var text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("The quick brown fox. ", 50)));
        Assert.Equal(text, PdfFilters.AsciiHex(Encoding.ASCII.GetBytes(Convert.ToHexString(text) + ">")));
        Assert.Equal(text, PdfFilters.Ascii85(Encoding.ASCII.GetBytes(Ascii85Encode(text) + "~>")));
        Assert.Equal(new byte[] { 1, 2, 3, 9, 9, 9, 9 }, PdfFilters.RunLength([2, 1, 2, 3, 253, 9, 128]));

        using var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(text);
        Assert.Equal(text, PdfFilters.Flate(compressed.ToArray()));
        // Truncated: what decodes is kept, nothing is thrown.
        var truncated = PdfFilters.Flate(compressed.ToArray().AsMemory(0, (int)compressed.Length / 2));
        Assert.True(truncated.Length > 0 && truncated.Length < text.Length);

        // PNG "up" predictor on two rows of three bytes: the second row adds to the first.
        var predicted = new byte[] { 0, 1, 2, 3, 2, 1, 1, 1 };
        var parms = new PdfDictionary().Set("Predictor", 12).Set("Columns", 3);
        Assert.Equal(new byte[] { 1, 2, 3, 2, 3, 4 }, PdfFilters.Predictor(predicted, parms).ToArray());
    }

    private static string Ascii85Encode(byte[] data)
    {
        var output = new StringBuilder();
        for (var i = 0; i < data.Length; i += 4)
        {
            var n = Math.Min(4, data.Length - i);
            uint value = 0;
            for (var k = 0; k < 4; k++)
                value = (value << 8) | (k < n ? data[i + k] : (byte)0);
            var digits = new char[5];
            for (var k = 4; k >= 0; k--)
            {
                digits[k] = (char)('!' + value % 85);
                value /= 85;
            }

            output.Append(digits, 0, n + 1);
        }

        return output.ToString();
    }

    [Fact]
    public void Rc4_matches_a_known_vector()
    {
        // Key "Key", plaintext "Plaintext" (Wikipedia's test vector): BBF316E8D940AF0AD3.
        var cipher = StandardSecurityHandler.Rc4(Encoding.ASCII.GetBytes("Key"), Encoding.ASCII.GetBytes("Plaintext"));
        Assert.Equal("BBF316E8D940AF0AD3", Convert.ToHexString(cipher));
    }

    [Fact]
    public async Task Mutated_files_open_or_fail_cleanly_and_never_hang()
    {
        var original = Bytes("sample-managed.pdf");
        var random = new Random(20261018);
        var opened = 0;
        var refused = 0;
        for (var round = 0; round < 400; round++)
        {
            var mutated = (byte[])original.Clone();
            var kind = round % 4;
            switch (kind)
            {
                case 0: // flip bytes
                    for (var k = 0; k < 1 + round % 20; k++)
                        mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
                    break;
                case 1: // truncate
                    mutated = mutated[..random.Next(16, mutated.Length)];
                    break;
                case 2: // cut a chunk out
                    var at = random.Next(mutated.Length);
                    var length = random.Next(1, Math.Min(2000, mutated.Length - at));
                    mutated = [.. mutated[..at], .. mutated[(at + length)..]];
                    break;
                default: // overwrite a run with junk
                    var start = random.Next(mutated.Length);
                    for (var k = start; k < Math.Min(mutated.Length, start + 64); k++)
                        mutated[k] = (byte)'x';
                    break;
            }

            var task = Task.Run(() =>
            {
                try
                {
                    var reader = PdfDocumentReader.Open(mutated);
                    foreach (var page in reader.Pages)
                    {
                        if (reader.Resolve(page.Dictionary["Contents"]) is PdfStream stream)
                            stream.Decode();
                    }

                    return true;
                }
                catch (PdfReadException)
                {
                    return false;
                }
            });
            var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.True(ReferenceEquals(finished, task), $"round {round} ({kind}) hung");
            if (await task)
                opened++;
            else
                refused++;
        }

        Assert.True(opened > 0, "no mutated file opened at all");
        Assert.True(refused < 400, "every mutated file was refused");
    }
}
