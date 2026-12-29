using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The three passes over an arithmetic-coded segment, a stripe column at a time. Each copies the decoder's state into
///     a local for the length of the pass, so its registers stay in machine registers, and hands it back at the end.
/// </summary>
/// <remarks>
///     Every index here is in range by construction, none read from the codestream: a word index is a column of a stripe,
///     or one beside, above or below it, inside the border <see cref="Decode" /> allocates; a coefficient index is a row
///     and column of the block; a window is nine bits, read from a table of 512 a group; a context is one of the 19. The
///     arrays are read through references, without the bounds check each read would otherwise carry.
/// </remarks>
internal sealed partial class Jpeg2000BlockDecoder
{
    private void Significance(ref MqState state, int plane)
    {
        var mq = state;
        var oneAndHalf = (1 << plane) | (1 << (plane - 1));
        ref var words = ref MemoryMarshal.GetArrayDataReference(_words);
        ref var contexts = ref MemoryMarshal.GetArrayDataReference(_contexts);
        ref var zero = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Jpeg2000Contexts.ZeroByWindow), _zero);
        int stride = _stride, width = _width, height = _height;
        var lastRowWindow = _lastRowWindow;
        for (int y0 = 0, s = stride + 1; y0 < height; y0 += 4, s += stride)
        {
            var rows = Math.Min(4, height - y0);
            for (var x = 0; x < width; x++)
            {
                var i = s + x;
                ref var word = ref Unsafe.Add(ref words, i);
                var w = word;
                // Nothing significant around the column, or all four coefficients significant already: nothing to propagate.
                if ((w & Window) == 0 || (rows == 4 && (w & OwnRows) == OwnRows))
                    continue;
                for (var r = 0; r < rows; r++)
                {
                    var window = (w >> (3 * r)) & (r == 3 ? lastRowWindow : 0x1FF);
                    if ((window & Itself) != 0 || (window & AroundItself) == 0)
                        continue;
                    w |= 1u << (VisitedShift + r);
                    word = w;
                    if (mq.Decode(ref Unsafe.Add(ref contexts, Unsafe.Add(ref zero, window))) == 0)
                        continue;
                    BecomeSignificant(ref word, r, (y0 + r) * width + x, SignOf(ref mq, ref word, r, window), oneAndHalf);
                    w = word;
                }
            }
        }

        state = mq;
    }

    private void Refinement(ref MqState state, int plane)
    {
        var mq = state;
        var half = 1 << (plane - 1);
        ref var words = ref MemoryMarshal.GetArrayDataReference(_words);
        ref var coefficients = ref MemoryMarshal.GetArrayDataReference(_coefficients);
        ref var contexts = ref MemoryMarshal.GetArrayDataReference(_contexts);
        int stride = _stride, width = _width, height = _height;
        var lastRowWindow = _lastRowWindow;
        for (int y0 = 0, s = stride + 1; y0 < height; y0 += 4, s += stride)
        {
            var rows = Math.Min(4, height - y0);
            for (var x = 0; x < width; x++)
            {
                ref var word = ref Unsafe.Add(ref words, s + x);
                var w = word;
                if ((w & OwnRows) == 0)
                    continue;
                for (var r = 0; r < rows; r++)
                {
                    var window = (w >> (3 * r)) & (r == 3 ? lastRowWindow : 0x1FF);
                    if ((window & Itself) == 0 || (w & (1u << (VisitedShift + r))) != 0)
                        continue;
                    var context = (w & (1u << (RefinedShift + r))) != 0 ? 16 : (window & AroundItself) != 0 ? 15 : 14;
                    // Half a plane further from zero for a 1, nearer for a 0, on either side: without a branch on the
                    // sign, which the data decides.
                    var step = (2 * mq.Decode(ref Unsafe.Add(ref contexts, context)) - 1) * half;
                    ref var coefficient = ref Unsafe.Add(ref coefficients, (y0 + r) * width + x);
                    var negative = coefficient >> 31;
                    coefficient += (step ^ negative) - negative;
                    w |= 1u << (RefinedShift + r);
                }

                word = w;
            }
        }

        state = mq;
    }

    // The cleanup pass also clears what the significance pass visited, for the next plane.
    private void Cleanup(ref MqState state, int plane)
    {
        var mq = state;
        var oneAndHalf = (1 << plane) | (1 << (plane - 1));
        ref var words = ref MemoryMarshal.GetArrayDataReference(_words);
        ref var contexts = ref MemoryMarshal.GetArrayDataReference(_contexts);
        ref var zero = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Jpeg2000Contexts.ZeroByWindow), _zero);
        int stride = _stride, width = _width, height = _height;
        uint lastRowWindow = _lastRowWindow, runMask = _runMask;
        for (int y0 = 0, s = stride + 1; y0 < height; y0 += 4, s += stride)
        {
            var rows = Math.Min(4, height - y0);
            for (var x = 0; x < width; x++)
            {
                ref var word = ref Unsafe.Add(ref words, s + x);
                var w = word;
                var r = 0;
                if (rows == 4)
                {
                    // Every coefficient significant or visited: nothing to code, only the visits to clear.
                    if ((((w >> 4) & 1) | ((w >> 6) & 2) | ((w >> 8) & 4) | ((w >> 10) & 8) | ((w >> VisitedShift) & 0xF)) == 0xF)
                    {
                        word = w & ~AllVisited;
                        continue;
                    }
                }

                // A run: four coefficients of a full stripe, none significant or visited, none with a significant neighbour.
                if (rows == 4 && (w & runMask) == 0)
                {
                    if (mq.Decode(ref Unsafe.Add(ref contexts, Jpeg2000Contexts.RunLength)) == 0)
                        continue;
                    r = mq.Decode(ref Unsafe.Add(ref contexts, Jpeg2000Contexts.Uniform)) << 1;
                    r |= mq.Decode(ref Unsafe.Add(ref contexts, Jpeg2000Contexts.Uniform));
                    var seen = (w >> (3 * r)) & (r == 3 ? lastRowWindow : 0x1FF);
                    BecomeSignificant(ref word, r, (y0 + r) * width + x, SignOf(ref mq, ref word, r, seen), oneAndHalf);
                    w = word;
                    r++;
                }

                for (; r < rows; r++)
                {
                    var window = (w >> (3 * r)) & (r == 3 ? lastRowWindow : 0x1FF);
                    if ((window & Itself) != 0 || (w & (1u << (VisitedShift + r))) != 0)
                        continue;
                    if (mq.Decode(ref Unsafe.Add(ref contexts, Unsafe.Add(ref zero, window))) == 0)
                        continue;
                    BecomeSignificant(ref word, r, (y0 + r) * width + x, SignOf(ref mq, ref word, r, window), oneAndHalf);
                    w = word;
                }

                word = w & ~AllVisited;
            }
        }

        state = mq;
    }

    // The sign of the coefficient in row r of the column word, 1 for negative, from the neighbours its window sees
    // (D.3.2): significance of west, east, north and south, and the sign of each significant one, index the table; north
    // and south signs are the column's own, west and east those of the words beside it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int SignOf(ref MqState mq, ref uint word, int r, uint window)
    {
        var significant = ((window >> 3) & 1) | ((window >> 4) & 2) | ((window << 1) & 4) | ((window >> 4) & 8);
        var own = word >> (SignShift + r);
        var signs = ((Unsafe.Add(ref word, -1) >> (SignShift + r + 1)) & 1) | (((Unsafe.Add(ref word, 1) >> (SignShift + r + 1)) & 1) << 1)
            | ((own & 1) << 2) | (((own >> 2) & 1) << 3);
        var sign = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Jpeg2000Contexts.SignByNeighbours), significant | ((signs & significant) << 4));
        return mq.Decode(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_contexts), sign & 0x7F)) ^ (sign >> 7);
    }

    // The coefficient in row r of the column word set to its first magnitude, and the news of it to the words that see it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void BecomeSignificant(ref uint word, int r, int index, int negative, int magnitude)
    {
        // Negated for a negative sign without a branch on it: the sign is the data's.
        Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_coefficients), index) = (magnitude ^ -negative) + negative;
        var row = 3 * (r + 1);
        var sign = (uint)negative;
        Unsafe.Add(ref word, -1) |= 1u << (row + 2);
        word |= (1u << (row + 1)) | (sign << (SignShift + r + 1));
        Unsafe.Add(ref word, 1) |= 1u << row;
        if (r == 0)
        {
            // Row 4 of the stripe above.
            ref var above = ref Unsafe.Add(ref word, -_stride);
            Unsafe.Add(ref above, -1) |= 1u << 17;
            above |= (1u << 16) | (sign << (SignShift + 5));
            Unsafe.Add(ref above, 1) |= 1u << 15;
        }
        else if (r == 3)
        {
            // Row -1 of the stripe below.
            ref var below = ref Unsafe.Add(ref word, _stride);
            Unsafe.Add(ref below, -1) |= 1u << 2;
            below |= (1u << 1) | (sign << SignShift);
            Unsafe.Add(ref below, 1) |= 1u;
        }
    }
}
