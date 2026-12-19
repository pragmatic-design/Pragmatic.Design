using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Documents.Csv;
using Pragmatic.Documents.Xlsx;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     <c>POST /api/catalog/properties/export</c> (#1142): the rows a request of <c>ThePropertyGrid</c> selects, as a CSV, XLSX or JSON file
///     with the grid's columns, read back here with the readers a consumer would use.
/// </summary>
public class GridExportTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Export = "/api/catalog/properties/export";

    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    [InlineData("json")]
    public async Task AFilteredSortedGrid_ReadsBackTheSameRowsInTheSameOrder(string format)
    {
        var city = $"Exp{Guid.NewGuid():N}"[..12];
        var two = await SeedPropertyAsync(city, starRating: 2);
        var five = await SeedPropertyAsync(city, starRating: 5);
        var four = await SeedPropertyAsync(city, starRating: 4);
        await SeedPropertyAsync($"Other{Guid.NewGuid():N}"[..12], starRating: 3);

        var rows = await ExportAsync(format, new
        {
            filter = new object[] { "city", "=", city },
            sort = new[] { new { selector = "stars", desc = true } },
        });

        rows.Select(r => r["code"]).Should().Equal([five, four, two]);
        rows.Select(r => r["stars"]).Should().Equal(["5", "4", "2"]);
    }

    /// <summary>A header is its translation when the module has one (<c>property.city</c>), and the column's name otherwise.</summary>
    [Fact]
    public async Task AHeader_IsTranslatedWhereTheModuleTranslatesIt()
    {
        var city = $"Hdr{Guid.NewGuid():N}"[..12];
        await SeedPropertyAsync(city, starRating: 3);

        var rows = await ExportAsync("csv", new { filter = new object[] { "city", "=", city } });

        rows.Should().HaveCount(1);
        rows[0].Keys.Should().Contain("City");
        rows[0].Keys.Should().NotContain("city");
        rows[0]["City"].Should().Be(city);
    }

    /// <summary>A format the grid does not offer, or none the server knows, is refused rather than answered in another.</summary>
    [Fact]
    public async Task AnUnknownFormat_IsRefused()
    {
        var response = await Client.PostAsJsonAsync($"{Export}?format=pdf", new { }, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>The export has a permission of its own: reading the grid is not enough to take every row of it away.</summary>
    [Fact]
    public async Task WithoutTheExportPermission_TheExportIsForbidden()
    {
        var reader = CreateClientWithPermissions("catalog.property.read");

        var response = await reader.PostAsJsonAsync($"{Export}?format=json", new { }, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<List<Dictionary<string, string?>>> ExportAsync(string format, object loadOptions)
    {
        var response = await Client.PostAsJsonAsync($"{Export}?format={format}", loadOptions, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        await using var file = await response.Content.ReadAsStreamAsync();

        return format switch
        {
            "csv" => FromCsv(file),
            "xlsx" => FromXlsx(file),
            _ => FromJson(file),
        };
    }

    private static List<Dictionary<string, string?>> FromCsv(Stream file)
    {
        var (headers, rows) = CsvReader.Read(file);
        return rows.Select(row => headers.Select((h, i) => (h, (string?)row[i])).ToDictionary(p => p.h, p => p.Item2)).ToList();
    }

    private static List<Dictionary<string, string?>> FromXlsx(Stream file)
    {
        var sheet = XlsxReader.Read(file).Sheets[0].Rows;
        var headers = sheet[0].Cells.Select(c => c.Value?.ToString() ?? "").ToList();
        return sheet.Skip(1)
            .Select(row => headers.Select((h, i) => (h, i < row.Cells.Count ? Text(row.Cells[i].Value) : null)).ToDictionary(p => p.h, p => p.Item2))
            .ToList();
    }

    private static List<Dictionary<string, string?>> FromJson(Stream file)
    {
        using var document = JsonDocument.Parse(file);
        return document.RootElement.EnumerateArray()
            .Select(row => row.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => p.Value.GetString(),
                _ => p.Value.GetRawText(),
            }))
            .ToList();
    }

    private static string? Text(object? value) => value switch
    {
        null => null,
        double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
    };

    private async Task<string> SeedPropertyAsync(string city, int starRating)
    {
        var code = $"EX-{Guid.NewGuid():N}"[..12];
        var response = await PostAsync("/api/properties", new
        {
            code,
            name = $"EX-{Guid.NewGuid():N}"[..20],
            city,
            country = "IT",
            starRating
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return code;
    }
}
