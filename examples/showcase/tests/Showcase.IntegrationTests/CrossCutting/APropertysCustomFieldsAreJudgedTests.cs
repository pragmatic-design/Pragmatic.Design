using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     <c>[HasCustomFields]</c> on <see cref="Property" />: a tenant defines its fields under <c>/api/catalog/custom-fields</c>, and every write of a
///     property is judged against them at the save — the value's kind, a required field, a choice's options, the field's write permission.
/// </summary>
/// <remarks>
///     <para>
///         The definitions are written through the endpoints the generator publishes for the boundary's table, and the property through its own
///         create and update; the values are read back through the repository, not from the response the write sent.
///     </para>
///     <para>
///         ⚠️ Each test defines fields of its own, with ids nobody else uses: the definitions table is the tenant's, shared by every test of the
///         suite. A <b>required</b> field is defined under a tenant of its own, or every other test creating a property would be refused.
///     </para>
/// </remarks>
public class APropertysCustomFieldsAreJudgedTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Route = CustomFieldRequests.Route;

    /// <summary>A permission the default client does not hold (the denial tests rely on its absence too).</summary>
    private const string Withheld = "rates.import";

    private static string NewFieldId() => CustomFieldRequests.NewFieldId();

    private static Task<HttpResponseMessage> DefineAsync(HttpClient client, string fieldId, string kind, bool required = false,
        object[]? options = null, string? read = null, string? write = null, int order = 0)
        => CustomFieldRequests.DefineAsync(client, fieldId, kind, required, options, read, write, order);

    private async Task<string> DefineAsync(string kind, bool required = false, object[]? options = null, string? read = null, string? write = null,
        HttpClient? client = null)
    {
        var fieldId = NewFieldId();
        var response = await DefineAsync(client ?? Client, fieldId, kind, required, options, read, write);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return fieldId;
    }

    private static Task<HttpResponseMessage> CreatePropertyAsync(HttpClient client, Dictionary<string, object?>? customFields)
        => CustomFieldRequests.CreatePropertyAsync(client, customFields);

    private Task<HttpResponseMessage> CreatePropertyAsync(Dictionary<string, object?>? customFields) => CreatePropertyAsync(Client, customFields);

    public static TheoryData<string, object, object> EveryKind => new()
    {
        { "Text", "east wing", 3 },
        { "TranslatedText", new Dictionary<string, string> { ["en"] = "East", ["it"] = "Est" }, "East" },
        { "Number", 3.5m, "three" },
        { "Boolean", true, "yes" },
        { "Date", "2026-12-17", "17/12/2026" },
        { "Link", "https://example.com/plan.pdf", "ftp://example.com/plan.pdf" },
    };

    [Theory]
    [MemberData(nameof(EveryKind))]
    public async Task AValueOfTheFieldsKind_IsWritten_AndAnotherIsRefused(string kind, object valid, object invalid)
    {
        var fieldId = await DefineAsync(kind);

        var written = await CreatePropertyAsync(new() { [fieldId] = valid });
        var refused = await CreatePropertyAsync(new() { [fieldId] = invalid });

        var id = await IdOfAsync(written);
        (await ValuesOfAsync(id)).ContainsKey(fieldId).Should().BeTrue();
        await ShouldBeRefusedAsync(refused, HttpStatusCode.UnprocessableEntity, fieldId, CustomFieldRefusal.WrongKind);
    }

    [Fact]
    public async Task AChoice_TakesAnActiveOption_AndRefusesAnUnknownOrRetiredOne()
    {
        var fieldId = await DefineAsync("Choice", options:
        [
            new { key = "east", label = new Dictionary<string, string> { ["en"] = "East" }, active = true },
            new { key = "west", label = new Dictionary<string, string> { ["en"] = "West" }, active = false },
        ]);

        (await CreatePropertyAsync(new() { [fieldId] = "east" })).StatusCode.Should().Be(HttpStatusCode.Created);
        await ShouldBeRefusedAsync(await CreatePropertyAsync(new() { [fieldId] = "north" }), HttpStatusCode.UnprocessableEntity, fieldId,
            CustomFieldRefusal.UnknownOption);
        await ShouldBeRefusedAsync(await CreatePropertyAsync(new() { [fieldId] = "west" }), HttpStatusCode.UnprocessableEntity, fieldId,
            CustomFieldRefusal.InactiveOption);
    }

    [Fact]
    public async Task AFieldNobodyDefined_IsRefused()
    {
        var fieldId = NewFieldId();

        await ShouldBeRefusedAsync(await CreatePropertyAsync(new() { [fieldId] = "x" }), HttpStatusCode.UnprocessableEntity, fieldId,
            CustomFieldRefusal.UnknownField);
    }

    [Fact]
    public async Task AFieldAnotherTenantDefined_IsUnknownHere()
    {
        var fieldId = await DefineAsync("Text", client: OtherTenant());

        await ShouldBeRefusedAsync(await CreatePropertyAsync(new() { [fieldId] = "x" }), HttpStatusCode.UnprocessableEntity, fieldId,
            CustomFieldRefusal.UnknownField);
    }

    [Fact]
    public async Task ARequiredField_MustHoldAValue()
    {
        var client = OtherTenant();
        var fieldId = await DefineAsync("Number", required: true, client: client);

        await ShouldBeRefusedAsync(await CreatePropertyAsync(client, customFields: null), HttpStatusCode.UnprocessableEntity, fieldId,
            CustomFieldRefusal.Required);
        (await CreatePropertyAsync(client, new() { [fieldId] = 2 })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task AFieldTheCallerMayNotWrite_IsRefused_AndTheRowKeepsItsValue()
    {
        var open = await DefineAsync("Text");
        var guarded = await DefineAsync("Text", write: Withheld);
        var id = await IdOfAsync(await CreatePropertyAsync(new() { [open] = "kept" }));

        var refused = await PutAsync($"/api/properties/{id}", new { id, customFields = new Dictionary<string, object?> { [guarded] = "x" } });

        await ShouldBeRefusedAsync(refused, HttpStatusCode.Forbidden, guarded, CustomFieldRefusal.NotWritable);
        (await ValuesOfAsync(id)).ContainsKey(guarded).Should().BeFalse("a refused write leaves nothing behind");
    }

    [Fact]
    public async Task AnUpdate_ChangesTheFieldsItSends_AndKeepsTheOthers()
    {
        var floor = await DefineAsync("Number");
        var wing = await DefineAsync("Text");
        var id = await IdOfAsync(await CreatePropertyAsync(new() { [floor] = 2, [wing] = "east" }));

        var response = await PutAsync($"/api/properties/{id}", new { id, customFields = new Dictionary<string, object?> { [floor] = 3 } });

        response.EnsureSuccessStatusCode();
        var values = await ValuesOfAsync(id);
        values[floor].GetInt32().Should().Be(3);
        values[wing].GetString().Should().Be("east");
    }

    [Fact]
    public async Task AnUpdate_RemovesAFieldSentAsNull()
    {
        var wing = await DefineAsync("Text");
        var id = await IdOfAsync(await CreatePropertyAsync(new() { [wing] = "east" }));

        var response = await PutAsync($"/api/properties/{id}", new { id, customFields = new Dictionary<string, object?> { [wing] = null } });

        response.EnsureSuccessStatusCode();
        (await ValuesOfAsync(id)).ContainsKey(wing).Should().BeFalse();
    }

    [Fact]
    public async Task TheForm_ListsTheCallersFields_OfItsTenantOnly()
    {
        var shown = await DefineAsync("Text");
        var readOnly = await DefineAsync("Text", write: Withheld);
        var hidden = await DefineAsync("Text", read: Withheld);
        var elsewhere = await DefineAsync("Text", client: OtherTenant());

        var response = await Client.GetAsync($"{Route}/{nameof(Property)}/form");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var fields = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.EnumerateArray()
            .ToDictionary(static f => f.GetProperty("fieldId").GetString()!, static f => f.GetProperty("writable").GetBoolean());
        fields[shown].Should().BeTrue();
        fields[readOnly].Should().BeFalse();
        fields.ContainsKey(hidden).Should().BeFalse("a field the caller may not read is not on its form");
        fields.ContainsKey(elsewhere).Should().BeFalse("another tenant's fields are its own");
    }

    /// <summary>The field is absent, not null; the one the caller may read comes back, and the row still holds both.</summary>
    [Fact]
    public async Task ASearch_LeavesOutAFieldTheCallerMayNotRead()
    {
        var shown = await DefineAsync("Text");
        var hidden = await DefineAsync("Text", read: Withheld);
        var name = $"CF Read {Guid.NewGuid():N}"[..24];
        var created = await Client.PostAsJsonAsync("/api/properties", new
        {
            code = $"CF{Guid.NewGuid():N}"[..12], name, city = "Rimini", country = "IT", starRating = 3,
            customFields = new Dictionary<string, object?> { [shown] = "east", [hidden] = "cost" },
        });
        var id = await IdOfAsync(created);

        var response = await Client.GetAsync($"/api/properties/search?name={Uri.EscapeDataString(name)}");

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        var item = JsonDocument.Parse(body).RootElement.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == id);
        item.TryGetProperty("customFields", out var fields).Should().BeTrue(body);
        fields.TryGetProperty(shown, out var value).Should().BeTrue(body);
        value.GetString().Should().Be("east");
        fields.TryGetProperty(hidden, out _).Should().BeFalse("a field the caller may not read is left out of what it reads");
        (await ValuesOfAsync(id)).ContainsKey(hidden).Should().BeTrue("the read leaves the row as it is");
    }

    /// <summary>
    ///     The search is cached and the entry is shared, so the caller's part is taken after the cache: a caller who may read the field asks
    ///     after one who may not, with the same query, and still gets it.
    /// </summary>
    [Fact]
    public async Task ACachedSearch_AnswersEachCallerItsOwnPart()
    {
        var hidden = await DefineAsync("Text", read: Withheld);
        var name = $"CF Cache {Guid.NewGuid():N}"[..24];
        var id = await IdOfAsync(await Client.PostAsJsonAsync("/api/properties", new
        {
            code = $"CF{Guid.NewGuid():N}"[..12], name, city = "Rimini", country = "IT", starRating = 3,
            customFields = new Dictionary<string, object?> { [hidden] = "cost" },
        }));
        var url = $"/api/properties/search?name={Uri.EscapeDataString(name)}";
        var reader = CreateClientWithPermissions("catalog.property.read", Withheld);

        (await FieldsOfAsync(Client, url, id)).TryGetProperty(hidden, out _).Should().BeFalse();
        var fields = await FieldsOfAsync(reader, url, id);

        fields.TryGetProperty(hidden, out var value).Should().BeTrue("the first caller's part is not what the next one reads");
        value.GetString().Should().Be("cost");
    }

    private static async Task<JsonElement> FieldsOfAsync(HttpClient client, string url, Guid id)
    {
        var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == id).GetProperty("customFields").Clone();
    }

    [Fact]
    public async Task AFieldDefinedTwice_IsAConflict()
    {
        var fieldId = await DefineAsync("Text");

        (await DefineAsync(Client, fieldId, "Text")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>A tenant of its own, for what would otherwise change every other test's writes.</summary>
    private HttpClient OtherTenant() => CreateClientAs("custom-fields-user", tenantId: $"cf-{Guid.NewGuid():N}"[..16]);

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string fieldId, CustomFieldRefusal reason)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        var problem = JsonDocument.Parse(body).RootElement;
        problem.GetProperty("fieldId").GetString().Should().Be(fieldId, body);
        problem.GetProperty("reason").GetString().Should().Be(reason.ToString(), body);
    }

    private static async Task<Guid> IdOfAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>The values the property holds, read back through the repository.</summary>
    private async Task<CustomFieldValues> ValuesOfAsync(Guid id)
    {
        using var tenant = TenantScope.BeginScope("test-tenant");
        using var scope = Services.CreateScope();
        var property = await scope.ServiceProvider.GetRequiredService<IReadRepository<Property>>().GetByIdAsync(id);
        return (property ?? throw new InvalidOperationException($"no property {id}")).CustomFields;
    }
}
