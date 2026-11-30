using System.Globalization;
using System.Text.Json;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The IPTC-IIM of ExifTool's own test images, and of files ExifTool wrote from them, against what ExifTool 13.64 reads
///     (References/Iptc/exiftool.json, <c>scripts/visual-references.py iptc</c>):
///     <list type="bullet">
///         <item>every dataset is the one ExifTool reads, with its value, every repetition in order, and no other;</item>
///         <item>text outside ASCII reads as ExifTool reads it, in UTF-8 when 1:90 declares it and Windows-1252 without;</item>
///         <item>the typed fields give ExifTool's values.</item>
///     </list>
/// </summary>
public class IptcIsReadAsExifToolReadsItTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Iptc");

    // ExifTool names datasets by record; with -D it gives the number alone. Its envelope record's (1) names, from IPTC.pm;
    // every other name in these files is the application record's (2).
    private static readonly HashSet<string> Envelope =
    [
        "EnvelopeRecordVersion", "Destination", "FileFormat", "FileVersion", "ServiceIdentifier", "EnvelopeNumber", "ProductID",
        "EnvelopePriority", "DateSent", "TimeSent", "CodedCharacterSet", "UniqueObjectName", "ARMIdentifier", "ARMVersion",
    ];

    // Datasets ExifTool converts even with -n: dates CCYYMMDD to CCYY:MM:DD, times HHMMSS±HHMM to HH:MM:SS±HH:MM.
    private static readonly HashSet<(byte, byte)> Dates = [(1, 70), (2, 30), (2, 37), (2, 47), (2, 55), (2, 62)];
    private static readonly HashSet<(byte, byte)> Times = [(1, 80), (2, 35), (2, 38), (2, 60), (2, 63)];

    // Blocks ExifTool finds outside the containers read here, by file: ExifTool.jpg carries two more after its image's end,
    // one in an AFCP trailer, as FotoStation.jpg and AFCP.jpg do (left out of the fixtures for that reason).
    private static readonly Dictionary<string, string[]> Trailers = new() { ["ExifTool.jpg"] = ["IPTC2", "IPTC3"] };

    [Fact]
    public void TheFiles_AreEachListedWithTheirProvenance() => ReferenceManifest.AssertComplete(Files);

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_block_exiftool_finds_is_read_or_declared_a_trailer(string file)
    {
        var groups = Expected(file).EnumerateObject().Where(p => p.Name != "SourceFile").Select(p => p.Name[..p.Name.IndexOf(':')]).Distinct();

        groups.Where(g => g != "IPTC").Should().BeEquivalentTo(Trailers.GetValueOrDefault(file, []));
    }

    public static TheoryData<string> Fixtures()
    {
        var data = new TheoryData<string>();
        foreach (var record in ExifTool())
            data.Add(record.GetProperty("SourceFile").GetString()!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_dataset_reads_as_exiftool_reads_it(string file)
    {
        var iptc = ImageMetadata.Read(File.ReadAllBytes(Path.Combine(Files, file))).Iptc;
        iptc.Should().NotBeNull($"ExifTool reads IPTC from {file}");

        var expected = new Dictionary<(byte, byte), List<JsonElement>>();
        foreach (var tag in Expected(file).EnumerateObject().Where(p => p.Name.StartsWith("IPTC:", StringComparison.Ordinal)))
        {
            var key = ((byte)(Envelope.Contains(tag.Name[5..]) ? 1 : 2), tag.Value.GetProperty("id").GetByte());
            var values = expected.TryGetValue(key, out var list) ? list : expected[key] = [];
            var value = tag.Value.GetProperty("val");
            values.AddRange(value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [value]);
        }

        var problems = new List<string>();
        foreach (var group in iptc!.DataSets.GroupBy(d => (d.Record, d.Number)))
        {
            if (!expected.Remove(group.Key, out var values))
            {
                problems.Add($"{group.Key} is read, and ExifTool does not list it");
                continue;
            }

            var read = group.ToList();
            if (read.Count != values.Count)
                problems.Add($"{group.Key} is read {read.Count} times, ExifTool {values.Count}");
            foreach (var (dataSet, value) in read.Zip(values))
            {
                if (!Same(dataSet, value))
                    problems.Add($"{group.Key} is {Show(dataSet)}, ExifTool {value.GetRawText()}");
            }
        }

        problems.AddRange(expected.Keys.Select(k => $"{k} is not read"));
        problems.Should().BeEmpty($"{file}: {string.Join("; ", problems)}");
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_typed_fields_give_exiftools_values(string file)
    {
        var iptc = ImageMetadata.Read(File.ReadAllBytes(Path.Combine(Files, file))).Iptc!;
        var tags = Expected(file);

        iptc.ObjectName.Should().Be(Text(tags, "ObjectName"));
        iptc.Caption.Should().Be(Text(tags, "Caption-Abstract"));
        iptc.Headline.Should().Be(Text(tags, "Headline"));
        iptc.Copyright.Should().Be(Text(tags, "CopyrightNotice"));
        iptc.Credit.Should().Be(Text(tags, "Credit"));
        iptc.Source.Should().Be(Text(tags, "Source"));
        iptc.City.Should().Be(Text(tags, "City"));
        iptc.SubLocation.Should().Be(Text(tags, "Sub-location"));
        iptc.State.Should().Be(Text(tags, "Province-State"));
        iptc.Country.Should().Be(Text(tags, "Country-PrimaryLocationName"));
        iptc.CountryCode.Should().Be(Text(tags, "Country-PrimaryLocationCode"));
        iptc.SpecialInstructions.Should().Be(Text(tags, "SpecialInstructions"));
        iptc.Keywords.Should().Equal(Texts(tags, "Keywords"));
        iptc.Creators.Should().Equal(Texts(tags, "By-line"));
        (iptc.DateCreated is { } d ? $"{d.Year:D4}:{d.Month:D2}:{d.Day:D2}" : null).Should().Be(Text(tags, "DateCreated"));
        iptc.IsUtf8.Should().Be(Text(tags, "CodedCharacterSet") == "\u001B%G");
    }

    // A dataset against ExifTool's value: a binary one as its number, or its length when ExifTool gives it as binary data; a
    // date or time in ExifTool's form; text as text, or as the number ExifTool gives a numeric text as.
    private static bool Same(IptcDataSet dataSet, JsonElement expected)
    {
        if (dataSet.IsBinary)
        {
            return expected.ValueKind == JsonValueKind.Number
                ? dataSet.Integer == expected.GetUInt32()
                : expected.GetString() == $"(Binary data {dataSet.Value.Length} bytes, use -b option to extract)";
        }

        var text = dataSet.Text!;
        var key = (dataSet.Record, dataSet.Number);
        if (Dates.Contains(key) && text.Length == 8)
            text = $"{text[..4]}:{text[4..6]}:{text[6..]}";
        else if (Times.Contains(key) && text.Length == 11)
            text = $"{text[..2]}:{text[2..4]}:{text[4..6]}{text[6..9]}:{text[9..]}";
        return expected.ValueKind switch
        {
            JsonValueKind.String => text == expected.GetString(),
            JsonValueKind.Number => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n == expected.GetDouble(),
            _ => false,
        };
    }

    private static string Show(IptcDataSet dataSet) => dataSet.IsBinary ? $"{dataSet.Value.Length} bytes" : $"\"{dataSet.Text}\"";

    private static string? Text(JsonElement tags, string name) =>
        tags.TryGetProperty($"IPTC:{name}", out var tag) ? tag.GetProperty("val") is var v && v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText() : null;

    private static List<string> Texts(JsonElement tags, string name)
    {
        if (!tags.TryGetProperty($"IPTC:{name}", out var tag))
            return [];
        var value = tag.GetProperty("val");
        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray().Select(v => v.ToString())] : [value.ToString()];
    }

    private static JsonElement Expected(string file) => ExifTool().Single(r => r.GetProperty("SourceFile").GetString() == file);

    private static List<JsonElement> ExifTool()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Files, "exiftool.json")));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
