using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     <c>POST /api/catalog/amenities/import</c> (#1142): a file of amenities, each row written through <c>CreateAmenityMutation</c>, or through
///     <c>UpdateAmenityMutation</c> when an amenity of the row's name exists; judged, permitted and audited as a write through the API is.
/// </summary>
public class EntityImportTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Import = "/api/catalog/amenities/import";

    /// <summary>
    ///     A dry run reports each row as the real run would treat it, and the header no member has, and writes nothing: the real run that
    ///     follows creates the row the dry run judged valid, rather than finding it already there.
    /// </summary>
    [Fact]
    public async Task ADryRun_ReportsEachRow_AndTheUnknownColumn_AndWritesNothing()
    {
        var name = $"IMP-{Guid.NewGuid():N}"[..18];
        var csv = $"name,category,colour\n{name},Spa,red\n,Spa,blue\n";

        var dry = await ImportAsync(csv, "amenities.csv", dryRun: true);

        var report = dry.GetProperty("report");
        report.GetProperty("dryRun").GetBoolean().Should().BeTrue();
        report.GetProperty("unknownColumns").EnumerateArray().Select(c => c.GetString()).Should().Equal(["colour"]);
        var rows = report.GetProperty("rows").EnumerateArray().ToList();
        rows.Should().HaveCount(2);
        Outcome(rows[0]).Should().Be("Created");
        Outcome(rows[1]).Should().Be("Refused");
        rows[1].GetProperty("problems").EnumerateArray().Select(p => p.GetProperty("code").GetString()).Should().Contain("validation.required");

        var real = await ImportAsync($"name,category\n{name},Spa\n", "amenities.csv", dryRun: false);

        Outcome(real.GetProperty("report").GetProperty("rows")[0]).Should().Be("Created", "the dry run wrote nothing the key could find");
    }

    /// <summary>The real run creates only the valid rows, and each one is audited as a create through the API is.</summary>
    [Fact]
    public async Task TheRealRun_CreatesOnlyTheValidRows_EachWithItsAuditEntry()
    {
        var first = $"IMP-{Guid.NewGuid():N}"[..18];
        var second = $"IMP-{Guid.NewGuid():N}"[..18];
        var json = JsonSerializer.Serialize(new object[]
        {
            new { name = first, category = "Spa", iconName = "spa" },
            new { name = "", category = "Spa" },
            new { name = second, category = "Fitness" },
        });

        var run = await ImportAsync(json, "amenities.json", dryRun: false);

        var rows = run.GetProperty("report").GetProperty("rows").EnumerateArray().ToList();
        rows.Select(Outcome).Should().Equal(["Created", "Refused", "Created"]);
        foreach (var created in new[] { rows[0], rows[2] })
        {
            var id = created.GetProperty("id").GetString();
            var amenity = await GetAsync<JsonElement>($"/api/amenities/by-id/{id}");
            amenity.GetProperty("name").GetString().Should().BeOneOf(first, second);

            var history = await GetAsync<JsonElement>($"/api/catalog/amenities/{id}/history");
            history.GetProperty("items").EnumerateArray().Should().Contain(e => e.GetProperty("member").GetString() == "Name");
        }
    }

    /// <summary>A row whose key names an existing amenity changes that amenity, and creates none.</summary>
    [Fact]
    public async Task ARowMatchedOnTheKey_UpdatesTheExistingRecord()
    {
        var name = $"IMP-{Guid.NewGuid():N}"[..18];
        var create = await PostAsync("/api/amenities", new { name, category = "General", iconName = "wifi" });
        create.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid();

        var run = await ImportAsync($"name,category,iconName\n{name},Spa,pool\n", "amenities.csv", dryRun: false);

        var row = run.GetProperty("report").GetProperty("rows")[0];
        Outcome(row).Should().Be("Updated");
        Guid.Parse(row.GetProperty("id").GetString()!).Should().Be(id);
        var amenity = await GetAsync<JsonElement>($"/api/amenities/by-id/{id}");
        amenity.GetProperty("category").ToString().Should().BeOneOf("Spa", "2");
        amenity.GetProperty("iconName").GetString().Should().Be("pool");
    }

    /// <summary>
    ///     A file above the job threshold is answered at once with a queued run, and the run is followed at its route until the job ends with
    ///     the report a run in the request would have given, every row written.
    /// </summary>
    [Fact]
    public async Task AFileAboveTheThreshold_RunsAsAJob_FollowedToItsReport()
    {
        var names = Enumerable.Range(0, 4).Select(_ => $"IMP-{Guid.NewGuid():N}"[..18]).ToList();
        var csv = "name,category\n" + string.Concat(names.Select(n => $"{n},Spa\n"));

        var queued = await ImportAsync(csv, "amenities.csv", dryRun: false);

        State(queued).Should().Be("Queued");
        queued.GetProperty("total").GetInt32().Should().Be(4);
        var id = queued.GetProperty("id").GetGuid();

        var run = await FollowAsync(id);

        State(run).Should().Be("Completed", run.ToString());
        run.GetProperty("processed").GetInt32().Should().Be(4);
        var rows = run.GetProperty("report").GetProperty("rows").EnumerateArray().ToList();
        rows.Select(Outcome).Should().Equal(["Created", "Created", "Created", "Created"]);
        var amenity = await GetAsync<JsonElement>($"/api/amenities/by-id/{rows[3].GetProperty("id").GetString()}");
        amenity.GetProperty("name").GetString().Should().Be(names[3]);
    }

    /// <summary>Following an import takes the import permission, as starting one does.</summary>
    [Fact]
    public async Task WithoutTheImportPermission_TheRunCannotBeFollowed()
    {
        var reader = CreateClientWithPermissions("catalog.amenity.read");

        var response = await reader.GetAsync($"/api/catalog/amenities/imports/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>The import has a permission of its own: creating amenities one by one is not the right to load a file of them.</summary>
    [Fact]
    public async Task WithoutTheImportPermission_TheImportIsForbidden()
    {
        var writer = CreateClientWithPermissions("catalog.amenity.create", "catalog.amenity.update");

        var response = await writer.PostAsync($"{Import}?dryRun=true", Upload("name\nx\n", "amenities.csv"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<JsonElement> ImportAsync(string content, string fileName, bool dryRun)
    {
        var response = await Client.PostAsync($"{Import}?dryRun={(dryRun ? "true" : "false")}", Upload(content, fileName));
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>The run once the job has ended, read at its route as a client would; the job runs on the host's own background worker.</summary>
    private async Task<JsonElement> FollowAsync(Guid id)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (true)
        {
            var run = await GetAsync<JsonElement>($"/api/catalog/amenities/imports/{id}");
            if (State(run) is "Completed" or "Failed" || DateTime.UtcNow > deadline)
                return run;
            await Task.Delay(250);
        }
    }

    private static string State(JsonElement run)
    {
        var state = run.GetProperty("state");
        return state.ValueKind == JsonValueKind.String
            ? state.GetString()!
            : state.GetInt32() switch { 0 => "Queued", 1 => "Running", 2 => "Completed", 3 => "Failed", var other => other.ToString() };
    }

    private static MultipartFormDataContent Upload(string content, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue(fileName.EndsWith(".json", StringComparison.Ordinal) ? "application/json" : "text/csv");
        form.Add(file, "file", fileName);
        return form;
    }

    /// <summary>The outcome by name, whether the host writes enums as names or as numbers.</summary>
    private static string Outcome(JsonElement row)
    {
        var outcome = row.GetProperty("outcome");
        return outcome.ValueKind == JsonValueKind.String
            ? outcome.GetString()!
            : outcome.GetInt32() switch { 0 => "Created", 1 => "Updated", 2 => "Refused", var other => other.ToString() };
    }
}
