using System.Buffers;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     <see cref="JpegEncoder.Write(PixelBuffer, Stream, int, bool, IccProfile?, ChromaSubsampling)" /> of 8-bit RGBA rows that arrive one
///     at a time, top to bottom (#988): one MCU height of rows (sixteen at 4:2:0, eight at 4:4:4) is gathered, made into the planes of
///     one row of MCUs, and walked into the emitter at once, so the encoder holds a band and never the image. The file is the whole-image encoder's, byte for byte. A single pass writes as the rows
///     arrive; optimised coding keeps the symbols, which <see cref="Finish" /> writes once the tables are fitted.
/// </summary>
internal sealed class JpegRowEncoder : IRowSink, IDisposable
{
    private readonly Stream _output;
    private readonly int _width;
    private readonly int _height;
    private readonly bool _optimize;
    private readonly IccProfile? _profile;
    private readonly byte[] _lumaQuant;
    private readonly byte[] _chromaQuant;
    private readonly ArrayPool<byte> _pool;
    private readonly int _bandRows;
    private readonly byte[] _band;
    private readonly JpegPlanes _planes;
    private readonly int[] _predictors = new int[3];
    private readonly JpegHuffmanBuilder? _dcLuma;
    private readonly JpegHuffmanBuilder? _acLuma;
    private readonly JpegHuffmanBuilder? _dcChroma;
    private readonly JpegHuffmanBuilder? _acChroma;
    private readonly JpegBitWriter? _writer;
    private JpegCountingEmitter _counting;
    private JpegDirectEmitter _direct;
    private int _rowsInBand;
    private int _received;
    private bool _finished;
    private bool _disposed;

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chroma" /> is not one of the enumeration's values.</exception>
    public JpegRowEncoder(int width, int height, Stream output, int quality = 85, bool optimizeCoding = true, IccProfile? profile = null,
        ChromaSubsampling chroma = ChromaSubsampling.Auto)
        : this(width, height, output, quality, optimizeCoding, profile, chroma, ArrayPool<byte>.Shared, ArrayPool<JpegCountingEmitter.Symbol>.Shared)
    {
    }

    /// <summary>As the public constructor, with the band and its planes rented from <paramref name="planes" />, which the tests count.</summary>
    internal JpegRowEncoder(int width, int height, Stream output, int quality, bool optimizeCoding, IccProfile? profile, ChromaSubsampling chroma,
        ArrayPool<byte> planes, ArrayPool<JpegCountingEmitter.Symbol> symbols)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentNullException.ThrowIfNull(output);
        var fullChroma = JpegEncoder.IsFullChroma(chroma, quality);
        if (profile is not null)
            JpegProfileSegments.Check(profile);

        _output = output;
        _width = width;
        _height = height;
        _optimize = optimizeCoding;
        _profile = profile;
        (_lumaQuant, _chromaQuant) = JpegQuantization.ForQuality(quality);
        _pool = planes;
        _bandRows = fullChroma ? 8 : 16;
        _band = planes.Rent(_bandRows * width * 4);
        try
        {
            _planes = JpegPlanes.Band(width, fullChroma, planes);
        }
        catch
        {
            planes.Return(_band);
            throw;
        }

        if (optimizeCoding)
        {
            _dcLuma = new JpegHuffmanBuilder();
            _acLuma = new JpegHuffmanBuilder();
            _dcChroma = new JpegHuffmanBuilder();
            _acChroma = new JpegHuffmanBuilder();
            _counting = new JpegCountingEmitter(symbols, _dcLuma, _acLuma, _dcChroma, _acChroma);
        }
        else
        {
            // A single pass knows its tables before any row: the headers go first, and each band's symbols straight after.
            JpegEncoder.WriteStandardHeaders(output, width, height, fullChroma, _lumaQuant, _chromaQuant, profile);
            _writer = new JpegBitWriter(output);
            _direct = new JpegDirectEmitter(_writer, JpegStandardHuffmanTables.Flattened);
        }
    }

    /// <summary>The next row, <c>4 × width</c> bytes of RGBA.</summary>
    /// <exception cref="InvalidOperationException">Every row has arrived already.</exception>
    public void Accept(Span<byte> row)
    {
        if (_received == _height)
            throw new InvalidOperationException($"The image is {_height} rows tall, and every one has arrived.");

        var stride = _width * 4;
        row[..stride].CopyTo(_band.AsSpan(_rowsInBand * stride, stride));
        _rowsInBand++;
        _received++;
        if (_rowsInBand == _bandRows || _received == _height)
            WalkBand();
    }

    /// <summary>The rest of the file once the last row has arrived: with optimised coding the headers and the whole scan, then EOI.</summary>
    /// <exception cref="InvalidOperationException">Rows are still missing.</exception>
    public void Finish()
    {
        if (_received != _height)
            throw new InvalidOperationException($"{_received} of the image's {_height} rows have arrived.");
        if (_finished)
            return;

        if (_optimize)
            JpegEncoder.WriteFitted(_output, _width, _height, _planes.FullChroma, _lumaQuant, _chromaQuant, _profile, _counting, _dcLuma!, _acLuma!, _dcChroma!, _acChroma!);
        else
            _writer!.Finish();
        _output.Write([0xFF, JpegMarker.Eoi]);
        _finished = true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _counting.Dispose();
        _planes.Dispose();
        _pool.Return(_band);
    }

    private void WalkBand()
    {
        _planes.Fill(_band, _width, _rowsInBand);
        if (_optimize)
            JpegEncoder.Walk(_planes, _lumaQuant, _chromaQuant, _predictors, ref _counting);
        else
            JpegEncoder.Walk(_planes, _lumaQuant, _chromaQuant, _predictors, ref _direct);
        _rowsInBand = 0;
    }
}
