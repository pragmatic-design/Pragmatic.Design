using System.Net.Http.Json;
using Showcase.Catalog.Entities;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>The requests the custom field tests make: a field defined under the catalog's definitions, a property created with values.</summary>
internal static class CustomFieldRequests
{
    public const string Route = "/api/catalog/custom-fields";

    /// <summary>A field id nobody else uses: the definitions table is the tenant's, shared by every test of the suite.</summary>
    public static string NewFieldId() => $"f{Guid.NewGuid():N}"[..20];

    public static async Task<HttpResponseMessage> DefineAsync(HttpClient client, string fieldId, string kind, bool required = false,
        object[]? options = null, string? read = null, string? write = null, int order = 0)
        => await client.PostAsJsonAsync(Route, new
        {
            entityType = nameof(Property),
            fieldId,
            kind,
            label = new Dictionary<string, string> { ["en"] = fieldId },
            required,
            options,
            order,
            readPermission = read,
            writePermission = write,
        });

    public static async Task<HttpResponseMessage> CreatePropertyAsync(HttpClient client, Dictionary<string, object?>? customFields,
        string name = "Custom Field Property")
        => await client.PostAsJsonAsync("/api/properties", new
        {
            code = $"CF{Guid.NewGuid():N}"[..12],
            name,
            city = "Rimini",
            country = "IT",
            starRating = 3,
            customFields,
        });
}
