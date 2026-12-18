using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     <see cref="CustomFieldOptions" /> on the wire: the same JSON array the column holds, <c>[{ "key", "label", "active" }]</c>. A list built
///     through a collection builder has no setter the serializer can fill, so a request body binds through this.
/// </summary>
public sealed class CustomFieldOptionsJsonConverter : JsonConverter<CustomFieldOptions>
{
    /// <inheritdoc />
    public override CustomFieldOptions Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // A JSON null never reaches here: the serializer reads it as no instance.
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException("The options are not a JSON array.");

        using var document = JsonDocument.ParseValue(ref reader);
        return CustomFieldOptions.Parse(document.RootElement.GetRawText());
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, CustomFieldOptions value, JsonSerializerOptions options)
    {
        Ensure.Ensure.ThrowIfNull(writer);
        Ensure.Ensure.ThrowIfNull(value);
        // Through a document, not as raw text: the column's text escapes for the database, a response escapes as its writer does.
        using var document = JsonDocument.Parse(value.ToJson());
        document.RootElement.WriteTo(writer);
    }
}
