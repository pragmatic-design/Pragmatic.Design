using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The XMP this module writes, read back by ExifTool 13.64 (References/Xmp/exiftool-written.json,
///     <c>scripts/visual-references.py xmp-written</c>), every group of the file, not XMP alone:
///     <list type="bullet">
///         <item>ExifTool read the very bytes written now: their SHA-256 is the one it recorded;</item>
///         <item>
///             a title, a headline and keywords set on every JPEG and PNG fixture carrying XMP, and on two without any, read
///             back as set, and every other tag of the source is there with the same value, and no other;
///         </item>
///         <item>
///             after <see cref="ImageMetadata.RemoveGps" />, no tag and no structure field anywhere is a position, and every
///             other tag is the source's: the EXIF GPS directory, <c>exif:GPS</c> in XMP, the IPTC Extension's location
///             fields, and a position in a JPEG's extended packet;
///         </item>
///         <item>everything in the file other than the XMP (and, for a removal, the EXIF) is the source's byte for byte.</item>
///     </list>
/// </summary>
public class XmpIsWrittenAsExifToolReadsItTests
{
    public const string Title = "Written by Pragmatic.Imaging";
    public const string Headline = "A headline set by Pragmatic.Imaging";
    public static readonly string[] Keywords = ["written", "Pragmatic.Imaging"];

    // Set by the reference script: the files are written there for ExifTool to read, instead of being checked.
    private const string OutputVariable = "PRAGMATIC_XMP_WRITTEN_TO";

    private const string ExtendedGps = "ExtendedGps.jpg";

    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References");

    // What the edit sets: the tags ExifTool reads it as.
    private static readonly string[] Edited = ["XMP-dc:Title", "XMP-photoshop:Headline", "XMP-dc:Subject"];

    public static TheoryData<string> Written() =>
    [
        "edited/XMP.jpg", "edited/ExtendedXMP.jpg", "edited/ExifTool.jpg", "edited/Google.jpg", "edited/MWG.jpg",
        "edited/PhotoMechanic.jpg", "edited/PNG.png", "added/Canon.jpg", "added/GPS.png",
        "nogps/XmpGps.jpg", "nogps/XmpGps.png", $"built/{ExtendedGps}", $"nogps/{ExtendedGps}",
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
            $"{name} is no longer the file ExifTool read: python -I scripts/visual-references.py xmp-written reads the new one");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void ExifTool_finds_every_tag_of_the_source_and_the_change(string name)
    {
        var kind = Kind(name);
        if (kind == "built")
            return; // the input of a removal, checked as its source below
        var written = Tags(Record(name));
        var source = Tags(Record(Source(name)));
        // How far what follows the metadata moved: a multi-picture index's images are at the end of the file.
        var moved = Write(name).Length - SourceBytes(name).Length;

        var problems = new List<string>();
        foreach (var (tag, value) in source)
        {
            if (kind != "nogps" && Edited.Contains(tag))
                continue;
            var expected = kind == "nogps" ? WithoutPositions(tag, value) : value;
            if (expected is null || Changes(tag, source, written))
                continue;
            if (tag.EndsWith(":MPImageStart", StringComparison.Ordinal) && expected != "0")
                expected = (long.Parse(expected, CultureInfo.InvariantCulture) + moved).ToString(CultureInfo.InvariantCulture);
            if (!written.TryGetValue(tag, out var after))
                problems.Add($"{tag} is gone");
            else if (after != expected)
                problems.Add($"{tag} is {after}, was {expected}");
        }

        foreach (var tag in written.Keys.Where(t => !source.ContainsKey(t) && (kind == "nogps" || !Edited.Contains(t))))
            problems.Add($"{tag} is new");

        if (kind == "nogps")
        {
            source.Any(t => WithoutPositions(t.Key, t.Value) != t.Value).Should().BeTrue($"{Source(name)} carries a position for its removal to show");
            problems.AddRange(written.Where(t => WithoutPositions(t.Key, t.Value) != t.Value).Select(t => $"{t.Key} still holds a position: {t.Value}"));
        }
        else
        {
            Expect(written, "XMP-dc:Title", Title, problems);
            Expect(written, "XMP-photoshop:Headline", Headline, problems);
            Expect(written, "XMP-dc:Subject", Keywords, problems);
        }

        problems.Should().BeEmpty($"{name}: {string.Join("; ", problems)}");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void Everything_but_the_metadata_written_is_the_source_byte_for_byte(string name)
    {
        if (Kind(name) == "built")
            return;
        var withExif = Kind(name) == "nogps";
        var written = Write(name);

        Without(AfcpRecords.Unpointed(written), withExif).Should().Equal(Without(AfcpRecords.Unpointed(SourceBytes(name)), withExif));
        AfcpRecords.Read(written).Should().Equal(AfcpRecords.Read(SourceBytes(name)));
        Packets(written).Should().Be(1, "the packet written replaces the one there was");
    }

    // How many main XMP packets the file holds: APP1 segments, or iTXt chunks.
    private static int Packets(byte[] file)
    {
        var header = file[0] == 0xFF ? "http://ns.adobe.com/xap/1.0/\0"u8 : "iTXtXML:com.adobe.xmp\0"u8;
        var count = 0;
        for (var at = file.AsSpan().IndexOf(header); at >= 0; count++)
        {
            var next = file.AsSpan(at + 1).IndexOf(header);
            at = next < 0 ? -1 : at + 1 + next;
        }

        return count;
    }

    private static byte[] SourceBytes(string name) =>
        Source(name) == $"built/{ExtendedGps}" ? ExtendedXmpWithAPosition.Build() : File.ReadAllBytes(SourcePath(name));

    // Tags whose change the writing explains, each checked where it is made:
    // - where the thumbnail lies moves with every EXIF block rewritten (the EXIF tests check its bytes), and a thumbnail
    //   of no bytes, as XMP.jpg's, is not pointed at any more;
    // - an extended packet rewritten is named by its new MD5 (XmpIsEditedTests checks it).
    private static bool Changes(string tag, Dictionary<string, string> source, Dictionary<string, string> written) => tag switch
    {
        "IFD1:ThumbnailOffset" => true,
        "IFD1:ThumbnailLength" => source[tag] == "0",
        "XMP-xmpNote:HasExtendedXMP" => written.ContainsKey(tag),
        _ => false,
    };

    private static void Expect(Dictionary<string, string> tags, string tag, object value, List<string> problems)
    {
        var expected = JsonSerializer.Serialize(value);
        if (!tags.TryGetValue(tag, out var actual) || actual != expected)
            problems.Add($"{tag} is {actual ?? "missing"}, set to {expected}");
    }

    private static byte[] Write(string name)
    {
        if (name == $"built/{ExtendedGps}")
            return ExtendedXmpWithAPosition.Build();
        if (name == $"nogps/{ExtendedGps}")
            return ImageMetadata.RemoveGps(ExtendedXmpWithAPosition.Build());

        var source = File.ReadAllBytes(SourcePath(name));
        return Kind(name) == "nogps"
            ? ImageMetadata.RemoveGps(source)
            : ImageMetadata.EditXmp(source, xmp => xmp
                .SetAlternative(XmpNamespaces.DublinCore, "title", Title)
                .SetText(XmpNamespaces.Photoshop, "Headline", Headline)
                .SetBag(XmpNamespaces.DublinCore, "subject", Keywords));
    }

    private static string Kind(string name) => name[..name.IndexOf('/')];

    // The record of the file a written one was made from: a fixture here, one in References/Exif, or the file built.
    private static string Source(string name)
    {
        var file = name[(name.IndexOf('/') + 1)..];
        return file == ExtendedGps ? $"built/{file}" : Kind(name) == "added" ? $"Exif/{file}" : $"Xmp/{file}";
    }

    private static string SourcePath(string name) => Path.Combine(References, Source(name));

    // The value with every position taken out: null for a tag named for a position, which goes whole; a structure's JSON
    // without its position fields.
    private static string? WithoutPositions(string tag, string value)
    {
        if (IsPosition(tag[(tag.IndexOf(':') + 1)..]) || tag.StartsWith("GPS:", StringComparison.Ordinal))
            return null;
        var node = JsonNode.Parse(value);
        Strip(node);
        return node?.ToJsonString() ?? value;

        static void Strip(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var key in o.Select(p => p.Key).Where(IsPosition).ToList())
                        o.Remove(key);
                    foreach (var (_, child) in o)
                        Strip(child);
                    break;
                case JsonArray a:
                    foreach (var child in a)
                        Strip(child);
                    break;
            }
        }
    }

    private static bool IsPosition(string name) => name.StartsWith("GPS", StringComparison.OrdinalIgnoreCase);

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

    // The file without its XMP, and with withExif without its EXIF too: a JPEG without those APP1 segments, a PNG without
    // the XMP iTXt and eXIf chunks.
    private static byte[] Without(byte[] file, bool withExif)
    {
        var kept = new List<byte>();
        if (file[0] == 0xFF)
        {
            kept.AddRange(file.AsSpan(0, 2));
            var at = 2;
            while (file[at + 1] != 0xDA)
            {
                var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at + 2));
                var data = file.AsSpan(at + 4);
                var dropped = file[at + 1] == 0xE1 && (data.StartsWith("http://ns.adobe.com/xap/1.0/\0"u8)
                                                       || data.StartsWith("http://ns.adobe.com/xmp/extension/\0"u8)
                                                       || (withExif && data.StartsWith("Exif\0\0"u8)));
                if (!dropped)
                    kept.AddRange(file.AsSpan(at, length));
                at += length;
            }

            kept.AddRange(file.AsSpan(at));
            return [.. kept];
        }

        kept.AddRange(file.AsSpan(0, 8));
        for (var at = 8; at < file.Length;)
        {
            var length = 12 + BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            var chunk = file.AsSpan(at + 4);
            var dropped = (chunk.StartsWith("iTXt"u8) && chunk[4..].StartsWith("XML:com.adobe.xmp\0"u8)) || (withExif && chunk.StartsWith("eXIf"u8));
            if (!dropped)
                kept.AddRange(file.AsSpan(at, length));
            at += length;
        }

        return [.. kept];
    }

    private static JsonElement Record(string file) =>
        Read().SingleOrDefault(r => r.GetProperty("SourceFile").GetString() == file) is { ValueKind: JsonValueKind.Object } record
            ? record
            : throw new InvalidOperationException($"ExifTool has not read {file}: python -I scripts/visual-references.py xmp-written");

    private static List<JsonElement> Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(References, "Xmp", "exiftool-written.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
