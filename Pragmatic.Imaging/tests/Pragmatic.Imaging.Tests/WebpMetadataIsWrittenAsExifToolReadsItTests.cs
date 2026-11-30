using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The EXIF and XMP this module writes into a WebP, read back by ExifTool 13.64 (References/Exif/webp-written.json,
///     <c>scripts/visual-references.py webp-written</c>), every group of the file. The sources: a WebP with EXIF, with XMP,
///     a bare VP8 and VP8L bitstream (which need the extended header to carry metadata), one with alpha, one animated.
///     <list type="bullet">
///         <item>ExifTool read the very bytes written now: their SHA-256 is the one it recorded;</item>
///         <item>it finds the values set, and every other tag of the source with its value, the image's size included;</item>
///         <item>after <see cref="ImageMetadata.RemoveGps" />, no GPS; after a strip, only what was kept;</item>
///         <item>every image chunk is the source's byte for byte, and the image decodes to the source's pixels.</item>
///     </list>
/// </summary>
public class WebpMetadataIsWrittenAsExifToolReadsItTests
{
    public const string Artist = "Written by Pragmatic.Imaging";
    public const string Title = "Written by Pragmatic.Imaging";

    // Set by the reference script: the files are written there for ExifTool to read, instead of being checked.
    private const string OutputVariable = "PRAGMATIC_WEBP_WRITTEN_TO";

    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References");

    public static TheoryData<string> Written() =>
    [
        "exif/Exif/GPS.webp", "nogps/Exif/GPS.webp", "exif/WebP/lossy-exif.webp", "exif/WebP/lossy-31x13.webp",
        "exif/WebP/animated-lossy.webp", "xmp/Xmp/RIFF.webp", "xmp/WebP/lossless-31x13.webp", "xmp/WebP/lossy-alpha-q75.webp",
        "stripped/Exif/GPS.webp", "stripped/WebP/lossy-exif.webp", "stripped/Xmp/RIFF.webp",
    ];

    [Theory]
    [MemberData(nameof(Written))]
    public void ExifTool_read_these_very_bytes(string name)
    {
        var written = Write(name);
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } directory)
        {
            var path = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, written);
            return;
        }

        var recorded = Record(name).GetProperty("Sha256").GetString();
        Convert.ToHexStringLower(SHA256.HashData(written)).Should().Be(recorded,
            $"{name} is no longer the file ExifTool read: python -I scripts/visual-references.py webp-written reads the new one");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void ExifTool_finds_every_tag_of_the_source_and_the_change(string name)
    {
        var kind = Kind(name);
        var written = Tags(Record(name));
        var source = Tags(Record(Source(name)));

        var problems = new List<string>();
        foreach (var (tag, value) in source)
        {
            if (Changes(kind, tag))
                continue;
            if (!written.TryGetValue(tag, out var after))
                problems.Add($"{tag} is gone");
            else if (after != value)
                problems.Add($"{tag} is {after}, was {value}");
        }

        foreach (var tag in written.Keys.Where(t => !source.ContainsKey(t) && !Changes(kind, t)))
            problems.Add($"{tag} is new: {written[tag]}");

        // The extended header's flags say what the file carries: EXIF and XMP as ExifTool finds them, the alpha and the
        // animation as the source had them.
        if (written.TryGetValue(Flags, out var text))
        {
            var flags = int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
            if ((flags & 0x08) != 0 != written.Keys.Any(t => t.StartsWith("IFD0:", StringComparison.Ordinal)))
                problems.Add($"the EXIF flag is {(flags & 0x08) != 0}");
            if ((flags & 0x04) != 0 != written.Keys.Any(t => t.StartsWith("XMP-", StringComparison.Ordinal)))
                problems.Add($"the XMP flag is {(flags & 0x04) != 0}");
            if (source.TryGetValue(Flags, out var before) && (flags & 0x12) != (int.Parse(before, System.Globalization.CultureInfo.InvariantCulture) & 0x12))
                problems.Add($"the alpha and animation flags are {flags & 0x12}, were {int.Parse(before, System.Globalization.CultureInfo.InvariantCulture) & 0x12}");
        }

        switch (kind)
        {
            case "exif":
                Expect(written, "IFD0:Artist", Artist, problems);
                break;
            case "xmp":
                Expect(written, "XMP-dc:Title", Title, problems);
                break;
            case "nogps":
                problems.AddRange(written.Keys.Where(IsGps).Select(t => $"{t} is still there"));
                source.Keys.Any(IsGps).Should().BeTrue($"{Source(name)} carries GPS for its removal to show");
                break;
            case "stripped":
                problems.AddRange(written.Keys.Where(t => IsMetadata(t) && !Kept(t)).Select(t => $"{t} is still there"));
                break;
        }

        problems.Should().BeEmpty($"{name}: {string.Join("; ", problems)}");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void The_image_is_the_sources_byte_for_byte_and_decodes_the_same(string name)
    {
        var source = File.ReadAllBytes(Path.Combine(References, Source(name)));
        var written = Write(name);

        Image(written).Should().Equal(Image(source));
        using var before = WebPDecoder.Decode(source);
        using var after = WebPDecoder.Decode(written);
        after.Pixels.SequenceEqual(before.Pixels).Should().BeTrue();
    }

    private const string Flags = "RIFF:WebP_Flags";

    // Tags a change is expected to touch, by kind; the extended header's flags with any of them, checked above.
    private static bool Changes(string kind, string tag) => tag == Flags || kind switch
    {
        "exif" => tag is "IFD0:Artist" or "IFD1:ThumbnailOffset",
        "xmp" => tag is "XMP-dc:Title",
        "nogps" => IsGps(tag) || tag == "IFD1:ThumbnailOffset",
        "stripped" => IsMetadata(tag),
        _ => false,
    };

    private static bool IsGps(string tag) => tag.StartsWith("GPS:", StringComparison.Ordinal) || tag.StartsWith("Composite:GPS", StringComparison.Ordinal);

    private static bool IsMetadata(string tag) =>
        tag.StartsWith("IFD", StringComparison.Ordinal) || tag.StartsWith("ExifIFD:", StringComparison.Ordinal)
        || tag.StartsWith("GPS:", StringComparison.Ordinal) || tag.StartsWith("InteropIFD:", StringComparison.Ordinal)
        || tag.StartsWith("XMP", StringComparison.Ordinal) || tag.StartsWith("Composite:", StringComparison.Ordinal);

    // What the strip keeps: the orientation, the artist and the copyright, as the EXIF IFD0 tags they are.
    private static bool Kept(string tag) => tag is "IFD0:Orientation" or "IFD0:Artist" or "IFD0:Copyright" or "Composite:ImageSize" or "Composite:Megapixels";

    private static void Expect(Dictionary<string, string> tags, string tag, string value, List<string> problems)
    {
        var expected = JsonNode.Parse(JsonSerializer.Serialize(value))!.ToJsonString();
        if (!tags.TryGetValue(tag, out var actual) || actual != expected)
            problems.Add($"{tag} is {actual ?? "missing"}, set to {expected}");
    }

    private static byte[] Write(string name)
    {
        var source = File.ReadAllBytes(Path.Combine(References, Source(name)));
        return Kind(name) switch
        {
            "exif" => ImageMetadata.EditExif(source, exif => exif.SetText(ExifIfd.Image, ExifTags.Artist, Artist)),
            "xmp" => ImageMetadata.EditXmp(source, xmp => xmp.SetAlternative(XmpNamespaces.DublinCore, "title", Title)),
            "nogps" => ImageMetadata.RemoveGps(source),
            _ => ImageMetadata.Strip(source, KeptMetadata.Orientation | KeptMetadata.Copyright | KeptMetadata.ColourProfile),
        };
    }

    private static string Kind(string name) => name[..name.IndexOf('/')];

    private static string Source(string name) => name[(name.IndexOf('/') + 1)..];

    // The image chunks, in order: what a writer of metadata must not touch.
    private static byte[] Image(byte[] webp)
    {
        var image = new List<byte>();
        for (var at = 12; at + 8 <= webp.Length;)
        {
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(webp.AsSpan(at + 4));
            var length = Math.Min(8 + size + (size & 1), webp.Length - at);
            var fourCc = System.Text.Encoding.ASCII.GetString(webp, at, 4);
            if (fourCc is "VP8 " or "VP8L" or "ALPH" or "ANIM" or "ANMF")
                image.AddRange(webp.AsSpan(at, length));
            at += length;
        }

        return [.. image];
    }

    // Every tag ExifTool read, as group:name to its value's JSON.
    private static Dictionary<string, string> Tags(JsonElement record)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in record.EnumerateObject())
        {
            if (property.Name is not ("SourceFile" or "Sha256"))
                tags[property.Name] = JsonNode.Parse(property.Value.GetRawText())!.ToJsonString();
        }

        return tags;
    }

    private static JsonElement Record(string file) =>
        Read().SingleOrDefault(r => r.GetProperty("SourceFile").GetString() == file) is { ValueKind: JsonValueKind.Object } record
            ? record
            : throw new InvalidOperationException($"ExifTool has not read {file}: python -I scripts/visual-references.py webp-written");

    private static List<JsonElement> Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(References, "Exif", "webp-written.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
