using Pragmatic.Imaging.Codecs.Jpeg;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     The Huffman table cache keeps serving the tables in use after more distinct tables than it holds have gone
///     through it, and never holds more than its limit.
/// </summary>
/// <remarks>
///     A cache that stopped adding once full kept the first tables it saw for the life of the process: after the
///     first few dozen files with fitted tables, every later file built its four tables again on every decode,
///     about 100 KB each time for a 4 MP photo.
/// </remarks>
public class JpegHuffmanTableCacheTests
{
    private const int Limit = 4;

    [Fact]
    public void A_table_asked_for_again_is_the_one_built_after_the_cache_filled()
    {
        var cache = new JpegHuffmanTableCache(Limit);
        for (var symbol = 0; symbol < Limit; symbol++)
            Get(cache, symbol);

        var first = Get(cache, Limit);
        var second = Get(cache, Limit);

        Assert.Same(first, second);
    }

    [Fact]
    public void The_cache_never_holds_more_than_its_limit()
    {
        var cache = new JpegHuffmanTableCache(Limit);
        for (var symbol = 0; symbol < 10 * Limit; symbol++)
        {
            Get(cache, symbol);
            Assert.InRange(cache.Count, 1, Limit);
        }
    }

    [Fact]
    public void The_same_definition_gives_the_same_table()
    {
        var cache = new JpegHuffmanTableCache(Limit);

        Assert.Same(Get(cache, 7), Get(cache, 7));
    }

    // One code of one bit for one symbol: a valid table, distinct for every symbol.
    private static JpegHuffmanTable Get(JpegHuffmanTableCache cache, int symbol)
    {
        var counts = new byte[16];
        counts[0] = 1;
        return cache.Get(counts, [(byte)symbol]);
    }
}
