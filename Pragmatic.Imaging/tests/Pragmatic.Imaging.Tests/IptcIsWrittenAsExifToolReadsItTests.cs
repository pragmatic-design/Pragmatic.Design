using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The IPTC this module writes, read back by ExifTool 13.64 (References/Iptc/exiftool-written.json,
///     <c>scripts/visual-references.py iptc-written</c>), every group of the file:
///     <list type="bullet">
///         <item>ExifTool read the very bytes written now: their SHA-256 is the one it recorded;</item>
///         <item>
///             a name, keywords and a caption Windows-1252 cannot hold, set on every JPEG and PNG fixture and on two files
///             without IPTC, read back as set, the block declared UTF-8; a city it can hold leaves the block as it was;
///         </item>
///         <item>
///             every other tag of the source is there with the same value, the other datasets re-encoded included, and no
///             other; Photoshop's IPTC digest is the new block's;
///         </item>
///         <item>
///             everything but the Photoshop resources, or the PNG profile, is the source's byte for byte, and a
///             multi-picture index still points at its images.
///         </item>
///     </list>
/// </summary>
public class IptcIsWrittenAsExifToolReadsItTests
{
    public const string ObjectName = "Written by Pragmatic.Imaging";
    public const string Caption = "A caption — 写真";
    public const string City = "Zürich €";
    public static readonly string[] Keywords = ["written", "Pragmatic.Imaging"];

    // Set by the reference script: the files are written there for ExifTool to read, instead of being checked.
    private const string OutputVariable = "PRAGMATIC_IPTC_WRITTEN_TO";

    private const string Mpf = "MetadataAfterTheIndex.jpg";

    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References");

    public static TheoryData<string> Written() =>
    [
        "edited/IPTC.jpg", "edited/ExifTool.jpg", "edited/GPS.jpg", "edited/MWG.jpg", "edited/PhotoMechanic.jpg",
        "edited/IPTC.png", "edited/Utf8.jpg", "edited/Latin.jpg", "latin/IPTC.jpg", "added/Canon.jpg", "added/GPS.png",
        $"built/{Mpf}", $"edited/{Mpf}",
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
            $"{name} is no longer the file ExifTool read: python -I scripts/visual-references.py iptc-written reads the new one");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void ExifTool_finds_every_tag_of_the_source_and_the_change(string name)
    {
        var kind = Kind(name);
        if (kind == "built")
            return; // the input of an edit, checked as its source below
        var written = Tags(Record(name));
        var source = Tags(Record(Source(name)));
        var moved = Write(name).Length - SourceBytes(name).Length;
        var changed = Changed(kind, source);

        var problems = new List<string>();
        foreach (var (tag, value) in written.Where(t => t.Key.StartsWith("ExifTool:Warning", StringComparison.Ordinal)))
        {
            if (!source.ContainsValue(value) && !(Trailers.TryGetValue(Source(name), out var declared) && Json(declared) == value))
                problems.Add($"ExifTool warns: {value}");
        }

        foreach (var (tag, value) in source)
        {
            if (changed.Contains(tag) || tag is "Photoshop:IPTCDigest" || tag.StartsWith("ExifTool:Warning", StringComparison.Ordinal))
                continue;
            var expected = value;
            if (tag.EndsWith(":MPImageStart", StringComparison.Ordinal) && expected != "0")
                expected = (long.Parse(expected, CultureInfo.InvariantCulture) + moved).ToString(CultureInfo.InvariantCulture);
            if (!written.TryGetValue(tag, out var after))
                problems.Add($"{tag} is gone");
            else if (after != expected)
                problems.Add($"{tag} is {after}, was {expected}");
        }

        foreach (var tag in written.Keys.Where(t => !source.ContainsKey(t) && !changed.Contains(t)))
            problems.Add($"{tag} is new: {written[tag]}");

        if (kind == "latin")
        {
            Expect(written, "IPTC:City", City, problems);
        }
        else
        {
            Expect(written, "IPTC:ObjectName", ObjectName, problems);
            Expect(written, "IPTC:Caption-Abstract", Caption, problems);
            Expect(written, "IPTC:Keywords", Keywords, problems);
            Expect(written, "IPTC:CodedCharacterSet", "\u001B%G", problems);
        }

        if (source.ContainsKey("Photoshop:IPTCDigest"))
        {
            var digest = Convert.ToHexStringLower(MD5.HashData(ImageMetadata.Read(Write(name)).Iptc!.Block));
            Expect(written, "Photoshop:IPTCDigest", digest, problems);
        }

        problems.Should().BeEmpty($"{name}: {string.Join("; ", problems)}");
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void Everything_but_the_iptc_is_the_source_byte_for_byte(string name)
    {
        if (Kind(name) == "built")
            return;
        var written = Write(name);

        Without(written).Should().Equal(Without(SourceBytes(name)));
        if (name.EndsWith(Mpf, StringComparison.Ordinal))
        {
            MetadataAfterTheIndex.Images(written).Select(Convert.ToHexString)
                .Should().Equal(MetadataAfterTheIndex.Images(SourceBytes(name)).Select(Convert.ToHexString));
        }
    }

    // The tags the edit sets, and the datasets a UTF-8 block or a new application record brings.
    private static HashSet<string> Changed(string kind, Dictionary<string, string> source) => kind == "latin"
        ? ["IPTC:City"]
        : ["IPTC:ObjectName", "IPTC:Keywords", "IPTC:Caption-Abstract", "IPTC:CodedCharacterSet", "IPTC:EnvelopeRecordVersion",
           .. source.ContainsKey("IPTC:ApplicationRecordVersion") ? Array.Empty<string>() : ["IPTC:ApplicationRecordVersion"]];

    // Warnings a written file may raise that its source did not, by source, each with the issue that removes it:
    // ExifTool.jpg's AFCP trailer holds offsets from the file's start, which a block of another size moves (#1065).
    // A source's own warning, as the stale IPTC digest several carry, may go: the digest written is checked below.
    private static readonly Dictionary<string, string> Trailers = new()
    {
        ["Iptc/ExifTool.jpg"] = "[minor] Adjusted AFCP offsets by 52",
    };

    // A value as Tags gives one: its JSON, normalised.
    private static string Json(object value) => JsonNode.Parse(JsonSerializer.Serialize(value))!.ToJsonString();

    private static void Expect(Dictionary<string, string> tags, string tag, object value, List<string> problems)
    {
        var expected = Json(value);
        if (!tags.TryGetValue(tag, out var actual) || actual != expected)
            problems.Add($"{tag} is {actual ?? "missing"}, set to {expected}");
    }

    private static byte[] Write(string name)
    {
        if (name == $"built/{Mpf}")
            return MetadataAfterTheIndex.Build();
        var source = SourceBytes(name);
        return Kind(name) == "latin"
            ? ImageMetadata.EditIptc(source, iptc => iptc.SetText(90, City))
            : ImageMetadata.EditIptc(source, iptc => iptc.SetText(5, ObjectName).SetText(120, Caption).SetTexts(25, Keywords));
    }

    private static string Kind(string name) => name[..name.IndexOf('/')];

    // The record of the file a written one was made from: a fixture here, one in References/Exif, or the file built.
    private static string Source(string name)
    {
        var file = name[(name.IndexOf('/') + 1)..];
        return file == Mpf ? $"built/{file}" : Kind(name) == "added" ? $"Exif/{file}" : $"Iptc/{file}";
    }

    private static byte[] SourceBytes(string name) =>
        Source(name) == $"built/{Mpf}" ? MetadataAfterTheIndex.Build() : File.ReadAllBytes(Path.Combine(References, Source(name)));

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

    // The file without its IPTC: a JPEG without its Photoshop APP13 segments and its multi-picture index, whose offsets
    // move (the images are checked where they lie); a PNG without its profile's text chunk.
    private static byte[] Without(byte[] file)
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
                var dropped = (file[at + 1] == 0xED && data.StartsWith("Photoshop 3.0\0"u8))
                              || (file[at + 1] == 0xE2 && data.StartsWith("MPF\0"u8));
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
            var dropped = chunk[..4].IndexOfAny("tzi"u8) == 0 && chunk[4..].StartsWith("Raw profile type iptc\0"u8);
            if (!dropped)
                kept.AddRange(file.AsSpan(at, length));
            at += length;
        }

        return [.. kept];
    }

    private static JsonElement Record(string file) =>
        Read().SingleOrDefault(r => r.GetProperty("SourceFile").GetString() == file) is { ValueKind: JsonValueKind.Object } record
            ? record
            : throw new InvalidOperationException($"ExifTool has not read {file}: python -I scripts/visual-references.py iptc-written");

    private static List<JsonElement> Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(References, "Iptc", "exiftool-written.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
