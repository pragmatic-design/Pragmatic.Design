using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     Decodes the first page of a list of segments (T.88 8.2): its page information, then each region decoded and
///     combined into the page, or kept for a later segment to refer to, up to the end of the page.
/// </summary>
internal sealed class Jbig2PageDecoder(Jbig2Budget budget)
{
    private const uint UnknownHeight = 0xFFFFFFFF;

    private readonly Dictionary<uint, Jbig2Bitmap> _kept = [];
    private readonly Dictionary<uint, Jbig2SymbolDictionary> _dictionaries = [];
    private readonly Dictionary<uint, Jbig2Bitmap[]> _patterns = [];
    private readonly Dictionary<uint, Jbig2HuffmanTable> _tables = [];
    private Jbig2Bitmap? _page;
    private bool _defaultBlack;
    private bool _heightUnknown;
    private bool _ended;

    public Jbig2Bitmap Decode(IEnumerable<Jbig2Segment> segments)
    {
        foreach (var segment in segments)
        {
            Apply(segment);
            if (_ended)
                break;
        }

        return _page ?? throw new ImageDecodeException("JBIG2: the data has no page information segment.");
    }

    private void Apply(Jbig2Segment segment)
    {
        switch (segment.Type)
        {
            case Jbig2Segment.PageInformation:
                if (_page is not null)
                    _ended = true;
                else
                    StartPage(segment.Data.Span);
                break;
            case Jbig2Segment.EndOfPage or Jbig2Segment.EndOfFile:
                _ended = _page is not null || segment.Type == Jbig2Segment.EndOfFile;
                break;
            case Jbig2Segment.EndOfStripe:
                EndStripe(segment.Data.Span);
                break;
            case Jbig2Segment.IntermediateGeneric or Jbig2Segment.ImmediateGeneric or Jbig2Segment.ImmediateLosslessGeneric:
                Keep(segment, Generic(segment));
                break;
            case Jbig2Segment.IntermediateRefinement or Jbig2Segment.ImmediateRefinement or Jbig2Segment.ImmediateLosslessRefinement:
                Keep(segment, Refinement(segment));
                break;
            case Jbig2Segment.SymbolDictionary:
                _dictionaries[segment.Number] = SymbolDictionaryDecoder.Decode(segment.Data, ReferredSymbols(segment), ReferredTables(segment),
                    segment.Referred.Select(_dictionaries.GetValueOrDefault).LastOrDefault(found => found is not null), budget);
                break;
            case Jbig2Segment.IntermediateText or Jbig2Segment.ImmediateText or Jbig2Segment.ImmediateLosslessText:
                Keep(segment, TextRegionSegmentDecoder.Decode(segment.Data, ReferredSymbols(segment), ReferredTables(segment), budget));
                break;
            case Jbig2Segment.PatternDictionary:
                _patterns[segment.Number] = PatternDictionaryDecoder.Decode(segment.Data, budget);
                break;
            case Jbig2Segment.IntermediateHalftone or Jbig2Segment.ImmediateHalftone or Jbig2Segment.ImmediateLosslessHalftone:
                Keep(segment, HalftoneRegionDecoder.Decode(segment.Data, ReferredPatterns(segment), budget));
                break;
            case Jbig2Segment.Tables:
                _tables[segment.Number] = Jbig2HuffmanTable.Read(segment.Data);
                break;
            default:
                // Profiles, extensions and types not in T.88: nothing a page is drawn from.
                break;
        }
    }

    // 7.4.2.2 (1) and 7.4.3.2 (2): the symbols of the dictionaries a segment refers to, in the order it refers to them.
    private List<Jbig2Bitmap> ReferredSymbols(Jbig2Segment segment)
    {
        var symbols = new List<Jbig2Bitmap>();
        foreach (var number in segment.Referred)
        {
            if (_dictionaries.TryGetValue(number, out var dictionary))
                symbols.AddRange(dictionary.Symbols);
        }

        return symbols;
    }

    // The table segments a segment refers to, in order: its custom Huffman tables take them one by one.
    private List<Jbig2HuffmanTable> ReferredTables(Jbig2Segment segment) =>
        [.. segment.Referred.Where(_tables.ContainsKey).Select(number => _tables[number])];

    // 7.4.5.2: a halftone region refers to exactly one pattern dictionary.
    private Jbig2Bitmap[] ReferredPatterns(Jbig2Segment segment)
    {
        foreach (var number in segment.Referred)
        {
            if (_patterns.TryGetValue(number, out var patterns))
                return patterns;
        }

        throw new ImageDecodeException($"JBIG2: halftone segment {segment.Number} refers to no pattern dictionary.");
    }

    private void StartPage(ReadOnlySpan<byte> data)
    {
        if (data.Length < 19)
            throw new ImageDecodeException("JBIG2: the page information segment is cut short.");
        var width = BinaryPrimitives.ReadUInt32BigEndian(data);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        _heightUnknown = height == UnknownHeight;
        if (_heightUnknown)
            height = 0;
        budget.CheckArea(width, height, "the page");
        _defaultBlack = (data[16] & 0x04) != 0;
        _page = new Jbig2Bitmap((int)width, (int)height, _defaultBlack);
    }

    // 7.4.10: on a page of unknown height the end of a stripe gives the height so far, its last row.
    private void EndStripe(ReadOnlySpan<byte> data)
    {
        if (_page is null || !_heightUnknown || data.Length < 4)
            return;
        GrowTo(BinaryPrimitives.ReadUInt32BigEndian(data) + 1L);
    }

    private Jbig2Bitmap Generic(Jbig2Segment segment)
    {
        var data = segment.Data.Span;
        var info = Jbig2RegionInfo.Read(data);
        if (data.Length <= Jbig2RegionInfo.Length)
            throw new ImageDecodeException("JBIG2: a generic region segment is cut short in its flags.");
        var flags = data[Jbig2RegionInfo.Length];
        var mmr = (flags & 1) != 0;
        var template = (flags >> 1) & 3;
        if ((flags & 0x10) != 0)
            throw new ImageDecodeException("JBIG2: a generic region with twelve adaptive pixels (T.88 Amendment 2) is not supported.");
        var adaptive = mmr ? 0 : 2 * GenericRegionDecoder.AdaptivePixels(template);
        var coded = Jbig2RegionInfo.Length + 1 + adaptive;
        if (data.Length < coded)
            throw new ImageDecodeException("JBIG2: a generic region segment is cut short in its adaptive pixels.");
        var (width, height) = Size(info.Width, segment.Rows ?? info.Height);
        return mmr
            ? GenericRegionDecoder.Mmr(segment.Data[coded..], width, height, budget)
            : GenericRegionDecoder.Arithmetic(segment.Data[coded..], width, height, template, (flags & 0x08) != 0,
                MemoryMarshal.Cast<byte, sbyte>(data.Slice(Jbig2RegionInfo.Length + 1, adaptive)), budget);
    }

    private Jbig2Bitmap Refinement(Jbig2Segment segment)
    {
        var data = segment.Data.Span;
        var info = Jbig2RegionInfo.Read(data);
        if (data.Length <= Jbig2RegionInfo.Length)
            throw new ImageDecodeException("JBIG2: a refinement region segment is cut short in its flags.");
        var flags = data[Jbig2RegionInfo.Length];
        var template = flags & 1;
        var adaptive = template == 0 ? 4 : 0;
        var coded = Jbig2RegionInfo.Length + 1 + adaptive;
        if (data.Length < coded)
            throw new ImageDecodeException("JBIG2: a refinement region segment is cut short in its adaptive pixels.");
        var (width, height) = Size(info.Width, info.Height);

        // 7.4.7.4: the region a segment refers to, or else the page restricted to the region's own area.
        Jbig2Bitmap reference;
        if (segment.Referred.Length > 0)
        {
            reference = _kept.GetValueOrDefault(segment.Referred[0])
                        ?? throw new ImageDecodeException($"JBIG2: refinement segment {segment.Number} refers to segment {segment.Referred[0]}, which is not a region kept for it.");
        }
        else
        {
            reference = (_page ?? throw new ImageDecodeException("JBIG2: a refinement region comes before the page information."))
                .Area(info.X, info.Y, width, height);
        }

        return RefinementRegionDecoder.Decode(segment.Data[coded..], width, height, template, (flags & 0x02) != 0,
            MemoryMarshal.Cast<byte, sbyte>(data.Slice(Jbig2RegionInfo.Length + 1, adaptive)), reference, 0, 0, budget);
    }

    private (int Width, int Height) Size(uint width, uint height)
    {
        budget.CheckArea(width, height, "a region");
        budget.Spend((long)width * height);
        return ((int)width, (int)height);
    }

    // An intermediate region is kept for the segments that refer to it; an immediate one is combined into the page.
    private void Keep(Jbig2Segment segment, Jbig2Bitmap region)
    {
        if (segment.Type is Jbig2Segment.IntermediateGeneric or Jbig2Segment.IntermediateRefinement or Jbig2Segment.IntermediateText
            or Jbig2Segment.IntermediateHalftone)
        {
            _kept[segment.Number] = region;
            return;
        }

        var page = _page ?? throw new ImageDecodeException("JBIG2: a region comes before the page information.");
        var info = Jbig2RegionInfo.Read(segment.Data.Span);
        if (_heightUnknown)
            GrowTo(info.Y + (long)region.Height);
        page.Compose(region, info.X, info.Y, info.Combination);
    }

    private void GrowTo(long height)
    {
        var page = _page!;
        if (height <= page.Height)
            return;
        budget.CheckArea(page.Width, height, "the page");
        page.GrowTo((int)height, _defaultBlack);
    }
}
