using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Codecs.Tiff;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The EXIF, XMP and IPTC this module writes into a TIFF, read back by ExifTool 13.64 (References/Exif/tiff-written.json,
///     <c>scripts/visual-references.py tiff-written</c>), every group and every page of the file. The sources: ExifTool's own
///     TIFF (big-endian, IPTC and a colour profile in its first directory), a two-page one, and one with Exif and GPS
///     directories and a maker note.
///     <list type="bullet">
///         <item>ExifTool read the very bytes written now: their SHA-256 is the one it recorded;</item>
///         <item>
///             it finds the values set, and every other tag of the source with its value: the entries of the image, and the
///             second page, included;
///         </item>
///         <item>after <see cref="ImageMetadata.RemoveGps" />, no GPS; after a strip, only what was kept;</item>
///         <item>each page decodes to the source's pixels.</item>
///     </list>
/// </summary>
public class TiffMetadataIsWrittenAsExifToolReadsItTests
{
    public const string Artist = "Written by Pragmatic.Imaging";
    public const string Title = "Written by Pragmatic.Imaging";

    // Set by the reference script: the files are written there for ExifTool to read, instead of being checked.
    private const string OutputVariable = "PRAGMATIC_TIFF_WRITTEN_TO";

    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References");

    public static TheoryData<string> Written() =>
    [
        "exif/Exif/ExifTool.tif", "exif/Tiff/coffee-two-pages.tiff", "exif/Tiff/custom_dir_EXIF_GPS.tiff",
        "xmp/Exif/ExifTool.tif", "xmp/Tiff/coffee-two-pages.tiff", "xmp/Tiff/custom_dir_EXIF_GPS.tiff",
        "iptc/Exif/ExifTool.tif", "iptc/Tiff/coffee-two-pages.tiff",
        "nogps/Tiff/custom_dir_EXIF_GPS.tiff",
        "stripped/Exif/ExifTool.tif", "stripped/Tiff/coffee-two-pages.tiff", "stripped/Tiff/custom_dir_EXIF_GPS.tiff",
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
            $"{name} is no longer the file ExifTool read: python -I scripts/visual-references.py tiff-written reads the new one");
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
            if (Changes(kind, tag, source))
                continue;
            if (!written.TryGetValue(tag, out var after))
                problems.Add($"{tag} is gone");
            else if (after != value)
                problems.Add($"{tag} is {after}, was {value}");
        }

        foreach (var tag in written.Keys.Where(t => !source.ContainsKey(t) && !Changes(kind, t, source)))
            problems.Add($"{tag} is new: {written[tag]}");

        switch (kind)
        {
            case "exif":
                Expect(written, "IFD0:Artist", Artist, problems);
                break;
            case "xmp":
                Expect(written, "XMP-dc:Title", Title, problems);
                break;
            case "iptc":
                Expect(written, "IPTC:ObjectName", Title, problems);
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
    public void Every_page_decodes_to_the_sources_pixels(string name)
    {
        var source = File.ReadAllBytes(Path.Combine(References, Source(name)));
        var written = Write(name);

        var sourcePages = Pages(source);
        var writtenPages = Pages(written);
        writtenPages.Count.Should().Be(sourcePages.Count, $"{name} keeps its pages");
        for (var page = 0; page < sourcePages.Count; page++)
        {
            using var before = TiffDecoder.Decode(AsFirstPage(source, sourcePages[page]));
            using var after = TiffDecoder.Decode(AsFirstPage(written, writtenPages[page]));
            after.Pixels.SequenceEqual(before.Pixels).Should().BeTrue($"{name}: page {page + 1} decodes differently");
        }
    }

    // Tags a change is expected to touch, by kind.
    private static bool Changes(string kind, string tag, Dictionary<string, string> source) => kind switch
    {
        "exif" => tag is "IFD0:Artist",
        "xmp" => tag.StartsWith("XMP", StringComparison.Ordinal) && !source.ContainsKey(tag) || tag == "XMP-dc:Title",
        "iptc" => tag is "IPTC:ObjectName" or "Photoshop:IPTCDigest"
                  || tag is "IPTC:ApplicationRecordVersion" && !source.ContainsKey(tag),
        "nogps" => IsGps(tag),
        // ExifTool reports one warning a file; the source's may be about a tag the strip removes. A new one is still new.
        "stripped" => IsMetadata(tag) || tag == "ExifTool:Warning" && source.ContainsKey(tag),
        _ => false,
    };

    private static bool IsGps(string tag) => tag.StartsWith("GPS:", StringComparison.Ordinal) || tag.StartsWith("Composite:GPS", StringComparison.Ordinal);

    // Metadata a strip may remove: not the entries of the image, nor the second page (IFD1), nor the colour profile.
    private static bool IsMetadata(string tag) =>
        tag.StartsWith("IFD0:", StringComparison.Ordinal) && !ImageTags.Contains(tag[5..])
        || tag.StartsWith("ExifIFD:", StringComparison.Ordinal) || tag.StartsWith("GPS:", StringComparison.Ordinal)
        || tag.StartsWith("InteropIFD:", StringComparison.Ordinal) || tag.StartsWith("XMP", StringComparison.Ordinal)
        || tag.StartsWith("IPTC:", StringComparison.Ordinal) || tag.StartsWith("Photoshop:", StringComparison.Ordinal)
        || tag.StartsWith("MakerNotes:", StringComparison.Ordinal)
        || tag.StartsWith("Composite:", StringComparison.Ordinal) && tag is not ("Composite:ImageSize" or "Composite:Megapixels");

    // What the strip keeps: the orientation, the artist and the copyright.
    private static bool Kept(string tag) => tag is "IFD0:Orientation" or "IFD0:Artist" or "IFD0:Copyright";

    // ExifTool's names for the tags of TiffImageTags these fixtures carry.
    private static readonly HashSet<string> ImageTags =
    [
        "SubfileType", "OldSubfileType", "ImageWidth", "ImageHeight", "BitsPerSample", "Compression", "PhotometricInterpretation",
        "Thresholding", "CellWidth", "CellLength", "FillOrder", "StripOffsets", "SamplesPerPixel", "RowsPerStrip",
        "StripByteCounts", "MinSampleValue", "MaxSampleValue", "XResolution", "YResolution", "PlanarConfiguration", "XPosition",
        "YPosition", "GrayResponseUnit", "GrayResponseCurve", "T4Options", "T6Options", "ResolutionUnit", "PageNumber",
        "TransferFunction", "Predictor", "WhitePoint", "PrimaryChromaticities", "ColorMap", "HalftoneHints", "TileWidth",
        "TileLength", "TileOffsets", "TileByteCounts", "SubIFD", "InkSet", "InkNames", "NumberofInks", "DotRange",
        "TargetPrinter", "ExtraSamples", "SampleFormat", "SMinSampleValue", "SMaxSampleValue", "TransferRange", "ClipPath",
        "XClipPathUnits", "YClipPathUnits", "Indexed", "JPEGTables", "OPIProxy", "JPEGProc", "ThumbnailOffset",
        "ThumbnailLength", "JPEGRestartInterval", "JPEGLosslessPredictors", "JPEGPointTransforms", "JPEGQTables",
        "JPEGDCTables", "JPEGACTables", "YCbCrCoefficients", "YCbCrSubSampling", "YCbCrPositioning", "ReferenceBlackWhite",
    ];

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
            "iptc" => ImageMetadata.EditIptc(source, iptc => iptc.SetText(5, Title)),
            "nogps" => ImageMetadata.RemoveGps(source),
            _ => ImageMetadata.Strip(source, KeptMetadata.Orientation | KeptMetadata.Copyright | KeptMetadata.ColourProfile),
        };
    }

    private static string Kind(string name) => name[..name.IndexOf('/')];

    private static string Source(string name) => name[(name.IndexOf('/') + 1)..];

    // The offset of each page's directory, in the order the chain gives them.
    private static List<uint> Pages(byte[] tiff)
    {
        var bigEndian = tiff[0] == 'M';
        var pages = new List<uint>();
        for (var offset = TiffTable.U32(tiff.AsSpan(4), bigEndian); offset != 0 && pages.Count < 16;)
        {
            pages.Add(offset);
            offset = TiffTable.Read(tiff, offset, bigEndian)!.Next;
        }

        return pages;
    }

    // The file with the header pointing at another page, which the decoder, reading the first, then decodes.
    private static byte[] AsFirstPage(byte[] tiff, uint page)
    {
        var copy = tiff.ToArray();
        if (tiff[0] == 'M')
            BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(4), page);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(4), page);
        return copy;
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
            : throw new InvalidOperationException($"ExifTool has not read {file}: python -I scripts/visual-references.py tiff-written");

    private static List<JsonElement> Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(References, "Exif", "tiff-written.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
