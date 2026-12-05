using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The stream overloads read and write the encoded image without making managed copies of it.
/// </summary>
/// <remarks>
///     The measure is the managed bytes allocated on the calling thread during one call, the fewest
///     over five calls made after a warm-up call has filled the shared array pool. The decoded pixels live in native memory and
///     are not counted: what is counted is what these overloads add on top, which used to scale with
///     the encoded image (a 80 KB copy buffer, a growing <see cref="MemoryStream" />, a
///     <c>ToArray()</c> of the encoded result). Measured on a 17,462-byte PNG, before and after the
///     change: Load 99,680 → 184 bytes, FromStream 65,760 → 64, EncodeTo 17,528 → 40, and the QR
///     code to a stream 14,128 → 112. What is left is a few fixed objects, hence the 1 KB bound.
/// </remarks>
public sealed class TheStreamPathsDoNotCopyTheImageTests
{
    private const long Bound = 1024;

    private static readonly byte[] Png = TestHelper.CreateTestPng(1024, 768);

    [NativeRequiredFact]
    public void LoadFromStream_AllocatesNoCopyOfTheInput()
    {
        var allocated = Measure(() =>
        {
            using var input = new MemoryStream(Png, writable: false);
            using var pipeline = ImagePipeline.Load(input);
        });

        allocated.Fewest.Should().BeLessThan(Bound,
            $"the input is {Png.Length} bytes and should not be copied into managed memory (samples: {allocated.Samples})");
    }

    [NativeRequiredFact]
    public void InfoFromStream_AllocatesNoCopyOfTheHeader()
    {
        var allocated = Measure(() =>
        {
            using var input = new MemoryStream(Png, writable: false);
            _ = ImageInfo.FromStream(input);
        });

        allocated.Fewest.Should().BeLessThan(Bound, $"the header should not be copied into managed memory (samples: {allocated.Samples})");
    }

    [NativeRequiredFact]
    public void EncodeToStream_AllocatesNoCopyOfTheOutput()
    {
        using var pipeline = ImagePipeline.Load(Png);
        var output = new MemoryStream(capacity: 8 * 1024 * 1024);

        var allocated = Measure(() =>
        {
            output.SetLength(0);
            pipeline.EncodeTo(output, ImageFormat.Png);
        });

        output.Length.Should().BeGreaterThan(0);
        allocated.Fewest.Should().BeLessThan(Bound,
            $"the encoded image is {output.Length} bytes and should go to the stream without a managed copy (samples: {allocated.Samples})");
    }

    /// <remarks>
    ///     The array overload has to allocate the file it returns, and nothing that grows with it besides: it
    ///     used to grow a <see cref="MemoryStream" /> by doubling and copy it out with <c>ToArray()</c>, three
    ///     to four times the file in all.
    /// </remarks>
    [Fact]
    public void EncodeToArray_AllocatesTheFileOnce()
    {
        using var pipeline = ImagePipeline.Load(Png);
        var length = 0;

        var allocated = Measure(() => length = pipeline.Encode(ImageFormat.Png).Length);

        length.Should().BeGreaterThan(0);
        allocated.Fewest.Should().BeLessThan(length + Bound,
            $"the encoded image is {length} bytes and should be allocated once, at its size (samples: {allocated.Samples})");
    }

    /// <remarks>
    ///     Measured as a difference, not a total: the symbol is now built in managed code, and its
    ///     module matrices are a fixed cost of the text (3,528 bytes for this one), where the native
    ///     encoder's were invisible to this count. What the test is for is a copy of the output, and a
    ///     copy grows with it: the same text at module size 40 is a PNG several times the one at 10, and
    ///     whatever the larger one allocates beyond the smaller is what scales.
    /// </remarks>
    [Fact]
    public void QrCodeToStream_AllocatesNoCopyOfTheOutput()
    {
        const string text = "https://example.com/a-reasonably-long-payload";
        var output = new MemoryStream(capacity: 4 * 1024 * 1024);

        var small = Measure(() =>
        {
            output.SetLength(0);
            QrCode.GeneratePng(text, output, moduleSize: 10);
        });
        var smallLength = output.Length;
        var large = Measure(() =>
        {
            output.SetLength(0);
            QrCode.GeneratePng(text, output, moduleSize: 40);
        });

        output.Length.Should().BeGreaterThan(smallLength * 3);
        (large.Fewest - small.Fewest).Should().BeLessThan(Bound,
            $"the PNG grew from {smallLength} to {output.Length} bytes and should go to the stream without a managed copy (samples: {small.Samples} / {large.Samples})");
    }

    /// <summary>
    ///     The fewest bytes one call allocated, over five calls after a warm-up, as text that carries
    ///     every sample for the failure message.
    /// </summary>
    /// <remarks>
    ///     A copy of the image happens on every call, so it is in every sample, the smallest included.
    ///     The minimum leaves out what the runtime allocates on the thread only now and then: the
    ///     gate, with eight suites running at once, once measured an <c>EncodeTo</c> call over the
    ///     bound that passed every run on its own.
    /// </remarks>
    private static (long Fewest, string Samples) Measure(Action call)
    {
        call();
        var samples = new long[5];
        for (var i = 0; i < samples.Length; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            call();
            samples[i] = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        return (samples.Min(), string.Join(", ", samples));
    }
}
