using System.Globalization;
using System.Text;
using ImageMagick;
using Pragmatic.Imaging.Codecs.Av1;
using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;
using Xunit.Abstractions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The managed AV1 encoder's CDEF and loop restoration, on the reference photographs at the default quality: the stream
///     signals both, as the managed decoder reads it, and each lowers what the encoder minimises, the squared error of
///     every plane against the source plus λ times the tiles' bits, against the same frame coded without it.
/// </summary>
public sealed class TheAv1LoopFiltersEarnTheirBitsTests(ITestOutputHelper output)
{
    // AvifEncoder's quantizer at quality 80, its default.
    private const int QIndex = 99;

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    [Fact]
    public void Every_photograph_codes_both_filters_and_each_lowers_error_plus_rate()
    {
        var table = new StringBuilder().AppendLine("photograph | all filters: cost (SSE, bytes) | no restoration | no CDEF");
        var failures = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Photographs, "*.png").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            using var magick = new MagickImage(path);
            magick.Depth = 8;
            var rgba = magick.ToByteArray(MagickFormat.Rgba);
            var (width, height) = ((int)magick.Width, (int)magick.Height);

            var all = Code(rgba, width, height, cdef: true, restoration: true);
            var noRestoration = Code(rgba, width, height, cdef: true, restoration: false);
            var noCdef = Code(rgba, width, height, cdef: false, restoration: true);
            table.AppendLine(CultureInfo.InvariantCulture, $"  {name} | {all} | {noRestoration} | {noCdef}");

            var syntax = all.Syntax;
            if (!syntax.Sequence.EnableCdef || !syntax.Sequence.EnableRestoration || !syntax.Sequence.EnableIntraEdgeFilter)
                failures.Add($"{name}: the sequence header does not enable CDEF, loop restoration and the intra edge filter");
            if (syntax.NonZeroCdef == 0)
                failures.Add($"{name}: no superblock is filtered by CDEF");
            if (syntax.RestoredUnits == 0)
                failures.Add($"{name}: no loop restoration unit is restored");
            if (all.Cost >= noRestoration.Cost)
                failures.Add($"{name}: loop restoration does not lower the cost");
            if (all.Cost >= noCdef.Cost)
                failures.Add($"{name}: CDEF does not lower the cost");
        }

        output.WriteLine(table.ToString());
        failures.Should().BeEmpty(table.ToString());
    }

    private static Coded Code(byte[] rgba, int width, int height, bool cdef, bool restoration)
    {
        var source = new Av1Planes();
        var recon = new Av1Planes();
        var encoder = new Av1FrameEncoder();
        source.Rent(width, height);
        recon.Rent(width, height);
        source.FromRgba(rgba);
        encoder.Cdef.Enabled = cdef;
        encoder.Restoration.Enabled = restoration;
        encoder.Encode(source, recon, QIndex);

        var sequence = Av1Headers.SequenceHeader(width, height);
        var prefix = new byte[Av1Headers.MostFramePrefix];
        var prefixLength = Av1Headers.WriteFramePrefix(encoder.Layout, encoder.Segmentation, encoder.FilterLevel,
            encoder.Cdef, encoder.Restoration, encoder.TileSizeBytes, encoder.TilesLength, prefix);
        var obus = new byte[sequence.Length + prefixLength + encoder.TilesLength];
        sequence.CopyTo(obus, 0);
        prefix.AsSpan(0, prefixLength).CopyTo(obus.AsSpan(sequence.Length));
        encoder.WriteTiles(obus.AsSpan(sequence.Length + prefixLength));
        var syntax = new FilterSyntax();
        Av1SyntaxDecoder.Decode(obus, syntax);

        var (chromaWidth, chromaHeight) = ((width + 1) >> 1, (height + 1) >> 1);
        var error = Sse(source.Y, recon.Y, recon.LumaWidth, width, height)
                    + Sse(source.U, recon.U, recon.ChromaWidth, chromaWidth, chromaHeight)
                    + Sse(source.V, recon.V, recon.ChromaWidth, chromaWidth, chromaHeight);
        var coded = new Coded(error, encoder.TilesLength, error + (encoder.Lambda * 8 * encoder.TilesLength), syntax);
        encoder.Release();
        source.Release();
        recon.Release();
        return coded;
    }

    private static long Sse(byte[] source, byte[] recon, int stride, int width, int height)
    {
        long sum = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var d = source[(y * stride) + x] - recon[(y * stride) + x];
                sum += d * d;
            }
        }

        return sum;
    }

    private sealed record Coded(long Error, int Bytes, double Cost, FilterSyntax Syntax)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Cost:0} ({Error}, {Bytes})");
    }

    /// <summary>What the managed decoder read of the loop filters: the headers, the CDEF indices, the restored units.</summary>
    private sealed class FilterSyntax : IAv1SyntaxObserver
    {
        private Av1FrameHeader _frame = null!;

        public Av1SequenceHeader Sequence { get; private set; } = null!;

        public int NonZeroCdef { get; private set; }

        public int RestoredUnits { get; private set; }

        public void Headers(Av1SequenceHeader sequence, Av1FrameHeader frame)
        {
            Sequence = sequence;
            _frame = frame;
        }

        public void Restoration(int plane, int unit, int type, ReadOnlySpan<int> coefficients)
        {
            if (type != 0)
                RestoredUnits++;
        }

        public void Cdef(int miRow, int miCol, int strength)
        {
            if (strength >= 0 && (_frame.CdefStrengths[strength] != 0 || _frame.CdefUvStrengths[strength] != 0))
                NonZeroCdef++;
        }

        public void ColorMap(int plane, int rows, int cols, ReadOnlySpan<byte> map, int stride)
        {
        }

        public void Block(int miRow, int miCol, Av1ModeInfo block, bool chromaReference, ReadOnlySpan<int> deltaLf)
        {
        }

        public void TransformBlock(
            int plane, int row, int col, int txSize, int txType, int eob, ReadOnlySpan<int> scanIndices, ReadOnlySpan<int> levels)
        {
        }
    }
}
