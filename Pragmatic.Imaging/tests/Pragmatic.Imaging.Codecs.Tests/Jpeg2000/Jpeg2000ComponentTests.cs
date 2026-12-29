using System.Runtime.CompilerServices;
using Pragmatic.Imaging.Codecs.Jpeg2000;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Jpeg2000;

public sealed class Jpeg2000ComponentTests
{
    // A block the pool received twice would be handed to two renters at once, and two decodes would write each other's
    // samples. A palette maps one component to two channels, so the same plane is disposed twice. The length is one no
    // other test rents, so nothing else takes the block in between.
    [Fact]
    public void Dispose_CalledTwice_GivesTheBlockBackOnce()
    {
        const int Length = 1_234_567;
        var plane = new Jpeg2000Plane(Length);

        plane.Dispose();
        plane.Dispose();

        using var first = new Jpeg2000Plane(Length);
        using var second = new Jpeg2000Plane(Length);
        Unsafe.AreSame(ref first.Span[0], ref second.Span[0]).Should().BeFalse();
    }

    [Fact]
    public void Row_AfterTheImageIsDisposed_Throws()
    {
        var image = Jpeg2000Decoder.Decode(Jpeg2000References.Read("rgb-reversible.j2k"));

        image.Dispose();

        Assert.Throws<ObjectDisposedException>(() => image.Components[0].Row(0).Length);
    }

    // The pixels are written over the first component's samples: each must come out as the components held it, and the
    // first component's plane becomes the pixels' memory, so the component no longer reads.
    [Theory]
    [InlineData("rgb-reversible.j2k")]
    [InlineData("rgb-irreversible.j2k")]
    [InlineData("rgba-jp2.jp2")]
    public void ToPixelBuffer_OfBytesInADecoderPlane_PacksThemInPlace(string input)
    {
        using var image = Jpeg2000Decoder.Decode(Jpeg2000References.Read(input));
        var alpha = image.Opacity >= 0 ? image.Components[image.Opacity] : null;
        var expected = new byte[image.Width * image.Height * 4];
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var at = 4 * (y * image.Width + x);
                expected[at] = (byte)image.Components[0].Row(y)[x];
                expected[at + 1] = (byte)image.Components[1].Row(y)[x];
                expected[at + 2] = (byte)image.Components[2].Row(y)[x];
                expected[at + 3] = alpha is null ? (byte)255 : (byte)alpha.Row(y)[x];
            }
        }

        using var pixels = Jpeg2000Pixels.ToPixelBuffer(image);

        pixels.Format.Should().Be(PixelFormat.Rgba8);
        pixels.Pixels.ToArray().Should().Equal(expected);
        Assert.Throws<ObjectDisposedException>(() => image.Components[0].Row(0).Length);
    }

    [Fact]
    public void Return_OfSamplesInAnArray_LeavesThemReadable()
    {
        var samples = new int[12];
        samples[5] = 7;
        var component = new Jpeg2000Component(4, 3, new Jpeg2000ComponentInfo(8, false, 1, 1), samples);

        component.Return();

        component.Row(1)[1].Should().Be(7);
    }
}
