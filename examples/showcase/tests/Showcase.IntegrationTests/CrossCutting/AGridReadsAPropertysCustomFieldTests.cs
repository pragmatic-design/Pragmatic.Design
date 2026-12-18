using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     The DevExpress grid on properties (<c>POST /api/properties/devexpress</c>) filters and sorts on a custom field the caller may read, named
///     <c>customFields.&lt;id&gt;</c> and typed by its definition (#1135); a row without the field is kept, and reads null.
/// </summary>
/// <remarks>
///     Each test creates its properties under a name of its own and filters on it too, so the rows other tests leave in the tenant are outside
///     every page asserted here.
/// </remarks>
public class AGridReadsAPropertysCustomFieldTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Grid = "/api/properties/devexpress";

    /// <summary>A permission the default client does not hold.</summary>
    private const string Withheld = "rates.import";

    [Fact]
    public async Task ANumberField_FiltersAndSortsAsNumbers_AndKeepsTheRowWithoutIt()
    {
        var weight = await DefineAsync("Number");
        var marker = Marker();
        // Neither the order the rows are written in nor their names' order: an unsorted page cannot pass for a sorted one.
        await CreateAsync(marker + "-a", new() { [weight] = 42 });
        await CreateAsync(marker + "-b", new() { [weight] = 7 });
        await CreateAsync(marker + "-c", new() { [weight] = 100 });
        await CreateAsync(marker + "-d", new() { [weight] = 9.5 });
        await CreateAsync(marker + "-e", new() { [weight] = 61 });
        await CreateAsync(marker + "-f", null);

        (await NamesAsync(Named(marker, [$"customFields.{weight}", ">", 10]))).Should().BeEquivalentTo([marker + "-a", marker + "-c", marker + "-e"]);
        (await NamesAsync(Named(marker, [$"customFields.{weight}", "=", null]))).Should().BeEquivalentTo([marker + "-f"]);

        // As numbers: 7, 9.5, 42, 61, 100 — as text "100" would come first. The row without the field is on the page, wherever its NULL sorts.
        string[] ascending = [marker + "-b", marker + "-d", marker + "-a", marker + "-e", marker + "-c"];
        var sorted = await NamesAsync(Named(marker), $"customFields.{weight}");
        sorted.Should().HaveCount(6);
        sorted.Where(n => n != marker + "-f").Should().Equal(ascending);
        var descending = await NamesAsync(Named(marker), $"customFields.{weight}", descending: true);
        descending.Where(n => n != marker + "-f").Should().Equal(ascending.Reverse());
    }

    [Fact]
    public async Task ATextAndABooleanField_FilterByTheirKind()
    {
        var wing = await DefineAsync("Text");
        var fragile = await DefineAsync("Boolean");
        var marker = Marker();
        await CreateAsync(marker + "-a", new() { [wing] = "east wing", [fragile] = true });
        await CreateAsync(marker + "-b", new() { [wing] = "west wing", [fragile] = false });
        await CreateAsync(marker + "-c", null);

        (await NamesAsync(Named(marker, [$"customFields.{wing}", "contains", "east"]))).Should().BeEquivalentTo([marker + "-a"]);
        (await NamesAsync(Named(marker, [$"customFields.{fragile}", "=", false]))).Should().BeEquivalentTo([marker + "-b"]);
        (await NamesAsync(Named(marker, [$"customFields.{fragile}", "=", null]))).Should().BeEquivalentTo([marker + "-c"]);
    }

    [Fact]
    public async Task AFieldTheCallerMayNotRead_IsRefusedAsUnknown_AndLeftOutOfTheRows()
    {
        var shown = await DefineAsync("Text");
        var hidden = await DefineAsync("Text", read: Withheld);
        var marker = Marker();
        await CreateAsync(marker + "-a", new() { [shown] = "east", [hidden] = "cost" });

        // Refused as a field nobody defined is: the answer does not tell the caller the field exists.
        var refused = await RefusalAsync(hidden);
        var nobodys = CustomFieldRequests.NewFieldId();
        var unknown = await RefusalAsync(nobodys);
        refused.Replace(hidden, "<field>", StringComparison.Ordinal).Should().Be(unknown.Replace(nobodys, "<field>", StringComparison.Ordinal));

        var row = (await PageAsync(Named(marker), sort: null)).Single();
        var fields = row.GetProperty("customFields");
        fields.GetProperty(shown).GetString().Should().Be("east");
        fields.TryGetProperty(hidden, out _).Should().BeFalse("the caller may not read it");
    }

    private async Task<string> RefusalAsync(string fieldId)
    {
        var response = await PostAsync(Grid, new { loadOptions = new { filter = new object[] { $"customFields.{fieldId}", "=", "cost" }, skip = 0, take = 50 } });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        return body;
    }

    private static string Marker() => $"grid-{Guid.NewGuid():N}"[..17];

    private static object[] Named(string marker, object?[]? clause = null)
        => clause is null ? ["name", "contains", marker] : [new object[] { "name", "contains", marker }, "and", clause];

    private async Task<string> DefineAsync(string kind, string? read = null)
    {
        var fieldId = CustomFieldRequests.NewFieldId();
        var response = await CustomFieldRequests.DefineAsync(Client, fieldId, kind, read: read);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return fieldId;
    }

    private async Task CreateAsync(string name, Dictionary<string, object?>? customFields)
    {
        var response = await CustomFieldRequests.CreatePropertyAsync(Client, customFields, name);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private async Task<string[]> NamesAsync(object[] filter, string? sort = null, bool descending = false)
        => [.. (await PageAsync(filter, sort, descending)).Select(r => r.GetProperty("name").GetString()!)];

    private async Task<JsonElement[]> PageAsync(object[] filter, string? sort, bool descending = false)
    {
        var response = await PostAsync(Grid, new
        {
            loadOptions = new { filter, sort = sort is null ? null : new[] { new { selector = sort, desc = descending } }, skip = 0, take = 50 },
        });
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created], await response.Content.ReadAsStringAsync());
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("items").EnumerateArray()];
    }
}
