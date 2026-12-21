// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>Palette mode: <c>read_palette_mode_info</c>, the colours, and the colour index map of <c>decode_color_map_tokens</c>.</summary>
internal sealed partial class Av1TileDecoder
{
    private const int PaletteMaxSize = 8;

    private readonly byte[][] _colorMap = [new byte[64 * 64], new byte[64 * 64]];

    /// <summary><c>palette_color_index_context_lookup</c>, by the hash of the three best scores.</summary>
    private static ReadOnlySpan<sbyte> PaletteContextLookup => [-1, -1, 0, -1, -1, 4, 3, 2, 1];

    private void ReadPaletteModeInfo()
    {
        var blockContext = Av1Blocks.PelsLog2[_mi.BlockSize] - 6;
        if (_mi.Mode == DcPred)
        {
            var context = (_aboveMi?.PaletteSizeY > 0 ? 1 : 0) + (_leftMi?.PaletteSizeY > 0 ? 1 : 0);
            if (_reader.Flag(_cdf.PaletteYMode(blockContext, context)))
            {
                _mi.PaletteSizeY = _reader.Symbol(_cdf.PaletteSize(0, blockContext), 7) + 2;
                ReadPaletteColorsY();
            }
        }

        if (_planes > 1 && _mi.UvMode == DcPred && _chromaRef
            && _reader.Flag(_cdf.PaletteUvMode(_mi.PaletteSizeY > 0 ? 1 : 0)))
        {
            _mi.PaletteSizeUv = _reader.Symbol(_cdf.PaletteSize(1, blockContext), 7) + 2;
            ReadPaletteColorsUv();
        }
    }

    private void ReadPaletteColorsY()
    {
        var n = _mi.PaletteSizeY;
        var colors = _mi.PaletteColors.AsSpan(0, PaletteMaxSize);
        Span<ushort> cached = stackalloc ushort[PaletteMaxSize];
        var cachedCount = ReadCachedColors(0, n, cached);
        if (cachedCount < n)
            ReadAscendingColors(colors, cachedCount, n, 1);
        MergeColors(colors, cached, n, cachedCount);
    }

    private void ReadPaletteColorsUv()
    {
        var n = _mi.PaletteSizeUv;
        var bitDepth = _sequence.BitDepth;
        var u = _mi.PaletteColors.AsSpan(PaletteMaxSize, PaletteMaxSize);
        Span<ushort> cached = stackalloc ushort[PaletteMaxSize];
        var cachedCount = ReadCachedColors(1, n, cached);
        if (cachedCount < n)
            ReadAscendingColors(u, cachedCount, n, 0);
        MergeColors(u, cached, n, cachedCount);

        var v = _mi.PaletteColors.AsSpan(2 * PaletteMaxSize, PaletteMaxSize);
        if (_reader.Bit() != 0)
        {
            var maximum = 1 << bitDepth;
            var bits = bitDepth - 4 + _reader.Literal(2);
            v[0] = (ushort)_reader.Literal(bitDepth);
            for (var i = 1; i < n; i++)
            {
                var delta = _reader.Literal(bits);
                if (delta != 0 && _reader.Bit() != 0)
                    delta = -delta;
                var value = v[i - 1] + delta;
                if (value < 0)
                    value += maximum;
                if (value >= maximum)
                    value -= maximum;
                v[i] = (ushort)value;
            }
        }
        else
        {
            for (var i = 0; i < n; i++)
                v[i] = (ushort)_reader.Literal(bitDepth);
        }
    }

    /// <summary>The flags that take colours from the neighbours' palettes, in the cache's order.</summary>
    private int ReadCachedColors(int plane, int n, Span<ushort> cached)
    {
        Span<ushort> cache = stackalloc ushort[2 * PaletteMaxSize];
        var cacheCount = PaletteCache(plane, cache);
        var count = 0;
        for (var i = 0; i < cacheCount && count < n; i++)
        {
            if (_reader.Bit() != 0)
                cached[count++] = cache[i];
        }

        return count;
    }

    /// <summary>
    ///     The colours the cache did not give, after <paramref name="start" /> of them came from it: the first as a literal,
    ///     the rest as ascending deltas of shrinking width. Luma's deltas are at least one, chroma's may be zero.
    /// </summary>
    private void ReadAscendingColors(Span<ushort> colors, int start, int n, int minimumDelta)
    {
        var bitDepth = _sequence.BitDepth;
        var index = start;
        colors[index++] = (ushort)_reader.Literal(bitDepth);
        if (index >= n)
            return;
        var bits = bitDepth - 3 + _reader.Literal(2);
        var range = (1 << bitDepth) - colors[index - 1] - minimumDelta;
        for (; index < n; index++)
        {
            var delta = _reader.Literal(bits) + minimumDelta;
            colors[index] = (ushort)Math.Clamp(colors[index - 1] + delta, 0, (1 << bitDepth) - 1);
            range -= colors[index] - colors[index - 1];
            bits = Math.Min(bits, CeilLog2(range));
        }
    }

    /// <summary>
    ///     <c>merge_colors</c>: the cached colours sorted into the transmitted ones, which sit after them. In place: the
    ///     read index never falls behind the write index.
    /// </summary>
    private static void MergeColors(Span<ushort> colors, ReadOnlySpan<ushort> cached, int n, int cachedCount)
    {
        if (cachedCount == 0)
            return;
        int cacheIndex = 0, transmitted = cachedCount;
        for (var i = 0; i < n; i++)
        {
            if (cacheIndex < cachedCount && (transmitted >= n || cached[cacheIndex] <= colors[transmitted]))
                colors[i] = cached[cacheIndex++];
            else
                colors[i] = colors[transmitted++];
        }
    }

    /// <summary><c>av1_ceil_log2</c>.</summary>
    private static int CeilLog2(int n)
    {
        if (n < 2)
            return 0;
        int i = 1, p = 2;
        while (p < n)
        {
            i++;
            p <<= 1;
        }

        return i;
    }

    /// <summary>
    ///     <c>av1_get_palette_cache</c>: the sorted union of the above and left palettes. The block above is left out on a
    ///     64-pixel row boundary, so a decoder need not keep palettes of the superblock row above.
    /// </summary>
    private int PaletteCache(int plane, Span<ushort> cache)
    {
        var above = _miRow % 16 != 0 ? _aboveMi : null;
        var left = _leftMi;
        var aboveCount = above is null ? 0 : plane == 0 ? above.PaletteSizeY : above.PaletteSizeUv;
        var leftCount = left is null ? 0 : plane == 0 ? left.PaletteSizeY : left.PaletteSizeUv;
        if (aboveCount == 0 && leftCount == 0)
            return 0;
        var aboveIndex = plane * PaletteMaxSize;
        var leftIndex = plane * PaletteMaxSize;
        var n = 0;
        while (aboveCount > 0 && leftCount > 0)
        {
            var vAbove = above!.PaletteColors[aboveIndex];
            var vLeft = left!.PaletteColors[leftIndex];
            if (vLeft < vAbove)
            {
                if (n == 0 || vLeft != cache[n - 1])
                    cache[n++] = vLeft;
                leftIndex++;
                leftCount--;
            }
            else
            {
                if (n == 0 || vAbove != cache[n - 1])
                    cache[n++] = vAbove;
                aboveIndex++;
                aboveCount--;
                if (vLeft == vAbove)
                {
                    leftIndex++;
                    leftCount--;
                }
            }
        }

        for (; aboveCount > 0; aboveCount--)
        {
            var value = above!.PaletteColors[aboveIndex++];
            if (n == 0 || value != cache[n - 1])
                cache[n++] = value;
        }

        for (; leftCount > 0; leftCount--)
        {
            var value = left!.PaletteColors[leftIndex++];
            if (n == 0 || value != cache[n - 1])
                cache[n++] = value;
        }

        return n;
    }

    /// <summary><c>av1_visit_palette</c> with <c>av1_decode_palette_tokens</c>.</summary>
    private void DecodePaletteTokens()
    {
        if (_mi.UseIntrabc)
            return;
        for (var plane = 0; plane < Math.Min(2, _planes); plane++)
        {
            var size = plane == 0 ? _mi.PaletteSizeY : _mi.PaletteSizeUv;
            if ((plane == 0 || _chromaRef) && size != 0)
                DecodeColorMap(plane, size);
        }
    }

    private void DecodeColorMap(int plane, int n)
    {
        var ssx = plane == 0 ? 0 : _ssx;
        var ssy = plane == 0 ? 0 : _ssy;
        var blockWidth = Av1Blocks.Wide(_mi.BlockSize);
        var blockHeight = Av1Blocks.High(_mi.BlockSize);
        var blockRows = _mbToBottomEdge >= 0 ? blockHeight : (_mbToBottomEdge >> 3) + blockHeight;
        var blockCols = _mbToRightEdge >= 0 ? blockWidth : (_mbToRightEdge >> 3) + blockWidth;
        var planeWidth = blockWidth >> ssx;
        var planeHeight = blockHeight >> ssy;
        var sub8X = plane > 0 && planeWidth < 4 ? 2 : 0;
        var sub8Y = plane > 0 && planeHeight < 4 ? 2 : 0;
        var width = planeWidth + sub8X;
        var height = planeHeight + sub8Y;
        var rows = (blockRows >> ssy) + sub8Y;
        var cols = (blockCols >> ssx) + sub8X;
        var map = _colorMap[plane];

        map[0] = (byte)ReadUniform(n);
        Span<byte> order = stackalloc byte[PaletteMaxSize];
        for (var i = 1; i < rows + cols - 1; i++)
        {
            for (var j = Math.Min(i, cols - 1); j >= Math.Max(0, i - rows + 1); j--)
            {
                var context = PaletteColorContext(map, width, i - j, j, n, order);
                var symbol = _reader.Symbol(_cdf.PaletteColor(plane, n, context), n);
                map[(i - j) * width + j] = order[symbol];
            }
        }

        _observer.ColorMap(plane, rows, cols, map, width);

        if (cols < width)
        {
            for (var i = 0; i < rows; i++)
                map.AsSpan(i * width + cols, width - cols).Fill(map[i * width + cols - 1]);
        }

        for (var i = rows; i < height; i++)
            map.AsSpan((rows - 1) * width, width).CopyTo(map.AsSpan(i * width, width));
    }

    /// <summary><c>av1_read_uniform</c>.</summary>
    private int ReadUniform(int n)
    {
        var l = 32 - int.LeadingZeroCount(n);
        var m = (1 << l) - n;
        var v = _reader.Literal(l - 1);
        return v < m ? v : (v << 1) - m + _reader.Literal(1);
    }

    /// <summary>
    ///     <c>av1_get_palette_color_index_context</c>: the colours ordered by how often the left, top-left and top
    ///     neighbours use them, and the context their best three scores hash to.
    /// </summary>
    private static int PaletteColorContext(byte[] map, int stride, int r, int c, int n, Span<byte> order)
    {
        Span<int> scores = stackalloc int[PaletteMaxSize];
        if (c > 0)
            scores[map[r * stride + c - 1]] += 2;
        if (c > 0 && r > 0)
            scores[map[(r - 1) * stride + c - 1]] += 1;
        if (r > 0)
            scores[map[(r - 1) * stride + c]] += 2;
        for (var i = 0; i < PaletteMaxSize; i++)
            order[i] = (byte)i;
        for (var i = 0; i < 3; i++)
        {
            var max = scores[i];
            var maxIndex = i;
            for (var j = i + 1; j < n; j++)
            {
                if (scores[j] > max)
                {
                    max = scores[j];
                    maxIndex = j;
                }
            }

            if (maxIndex == i)
                continue;
            var maxScore = scores[maxIndex];
            var maxColor = order[maxIndex];
            for (var k = maxIndex; k > i; k--)
            {
                scores[k] = scores[k - 1];
                order[k] = order[k - 1];
            }

            scores[i] = maxScore;
            order[i] = maxColor;
        }

        return PaletteContextLookup[scores[0] + scores[1] * 2 + scores[2] * 2];
    }
}
