using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Avif;

/// <summary>
///     The AVIF container's reader against its writer, and against damage: a file cut short anywhere, or with any byte
///     changed, is refused with an <see cref="ImageDecodeException" /> or read, and never fails with another exception.
///     That the two ends are right about the format, and not only about each other, is shown in Pragmatic.Imaging.Tests,
///     against the native encoder's files and ImageMagick.
/// </summary>
public class AvifContainerTests
{
    // av1C of an 8-bit 4:2:0 Main profile stream at level 3.0, with a configuration OBU after the fixed part.
    private static readonly Av1Configuration Configuration = new(0, 4, false, false, false, false, true, true, 0, null, [0x0A, 0x05, 0x00]);

    private static readonly byte[] Payload = [0x0A, 0x0B, 0x00, 0x00, 0x00, 0x24, 0xC6, 0xFF, 0xFF, 0xD8, 0x00, 0x32, 0x10, 0x10, 0x01];

    [Fact]
    public void What_the_writer_writes_the_reader_reads()
    {
        var colour = AvifColour.Srgb with { IccProfile = [1, 2, 3, 4] };
        var file = AvifContainerWriter.Write(Payload, 640, 480, Configuration, colour);

        var image = AvifContainer.Read(file);

        (image.Width, image.Height).Should().Be((640, 480));
        image.Configuration.ConfigObus.Should().Equal(Configuration.ConfigObus);
        (image.Configuration with { ConfigObus = [] }).Should().Be(Configuration with { ConfigObus = [] });
        image.BitDepth.Should().Be(8);
        (image.Colour with { IccProfile = null }).Should().Be(AvifColour.Srgb);
        image.Colour.IccProfile.Should().Equal(1, 2, 3, 4);
        image.Primary.Data(file).ToArray().Should().Equal(Payload);
        image.Items.Should().HaveCount(1);
        AvifContainer.IsAvif(file).Should().BeTrue();
    }

    [Fact]
    public void Identify_needs_the_bytes_up_to_the_end_of_the_meta_box_and_no_more()
    {
        var file = AvifContainerWriter.Write(Payload, 640, 480, Configuration, AvifColour.Srgb);
        var metaEnd = file.Length - Payload.Length - 8;

        AvifContainer.Identify(file.AsSpan(0, metaEnd)).Should().Be((640, 480));
        var cut = () => AvifContainer.Identify(file.AsSpan(0, metaEnd - 1));
        cut.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void A_file_cut_short_anywhere_is_refused_as_damaged()
    {
        var file = AvifContainerWriter.Write(Payload, 640, 480, Configuration, AvifColour.Srgb);

        var problems = new List<string>();
        for (var length = 0; length < file.Length; length++)
        {
            Expect(file.AsSpan(0, length).ToArray(), $"cut to {length} bytes", problems, mustFail: true);
        }

        problems.Should().BeEmpty(string.Join("; ", problems));
    }

    [Fact]
    public void A_file_with_any_byte_changed_is_read_or_refused_as_damaged()
    {
        var file = AvifContainerWriter.Write(Payload, 640, 480, Configuration, AvifColour.Srgb with { IccProfile = [1, 2, 3, 4] });

        var problems = new List<string>();
        foreach (var value in new byte[] { 0x00, 0xFF, 0x7F, 0x01 })
        {
            for (var at = 0; at < file.Length; at++)
            {
                var damaged = (byte[])file.Clone();
                damaged[at] = value;
                Expect(damaged, $"byte {at} set to 0x{value:X2}", problems, mustFail: false);
            }
        }

        problems.Should().BeEmpty(string.Join("; ", problems));
    }

    [Fact]
    public void An_extent_past_the_end_of_the_file_is_refused()
    {
        var file = AvifContainerWriter.Write(Payload, 640, 480, Configuration, AvifColour.Srgb);
        // The iloc box ends with the extent's offset and length; one more byte than the file has.
        var ilocEnd = file.AsSpan().IndexOf("iloc"u8) - 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(file.AsSpan().IndexOf("iloc"u8) - 4));
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(ilocEnd - 4), (uint)Payload.Length + 1);

        var read = () => AvifContainer.Read(file);

        read.Should().Throw<ImageDecodeException>().WithMessage("*past the end*");
    }

    [Fact]
    public void An_image_sequence_is_refused()
    {
        byte[] sequence = [.. Box("ftyp"u8, [.. "avis"u8, 0, 0, 0, 0, .. "avis"u8, .. "msf1"u8]), .. Box("moov"u8, [])];

        var read = () => AvifContainer.Identify(sequence);

        read.Should().Throw<ImageDecodeException>().WithMessage("*sequence*");
    }

    [Fact]
    public void A_heic_file_is_not_an_avif()
    {
        byte[] heic = [.. Box("ftyp"u8, [.. "heic"u8, 0, 0, 0, 0, .. "mif1"u8, .. "heic"u8]), .. Box("meta"u8, [0, 0, 0, 0])];

        AvifContainer.IsAvif(heic).Should().BeFalse();
    }

    [Fact]
    public void A_file_whose_brand_is_compatible_and_not_major_is_an_avif()
    {
        byte[] file = [.. Box("ftyp"u8, [.. "mif1"u8, 0, 0, 0, 0, .. "mif1"u8, .. "avif"u8])];

        AvifContainer.IsAvif(file).Should().BeTrue();
    }

    private static void Expect(byte[] file, string what, List<string> problems, bool mustFail)
    {
        foreach (var (name, call) in new (string, Action)[] { ("Identify", () => AvifContainer.Identify(file)), ("Read", () => AvifContainer.Read(file)) })
        {
            var thrown = Record.Exception(call);
            // A cut that leaves the whole meta box is a header Identify reads; only Read needs the payload.
            if (thrown is null && mustFail && name == "Read")
                problems.Add($"{what}: Read succeeded");
            else if (thrown is not null and not ImageDecodeException)
                problems.Add($"{what}: {name} threw {thrown.GetType().Name}: {thrown.Message}");
        }
    }

    private static byte[] Box(ReadOnlySpan<byte> type, byte[] payload)
    {
        var box = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        type.CopyTo(box.AsSpan(4));
        payload.CopyTo(box, 8);
        return box;
    }
}
