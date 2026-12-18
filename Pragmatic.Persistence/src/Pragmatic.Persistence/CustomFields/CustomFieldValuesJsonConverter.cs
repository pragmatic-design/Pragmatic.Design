using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     <see cref="CustomFieldValues" /> on the wire: the same JSON object the column holds. A read-only dictionary has no setter the serializer
///     can fill, so a request body binds through this, and a response writes the object as it is.
/// </summary>
public sealed class CustomFieldValuesJsonConverter : JsonConverter<CustomFieldValues>
{
    /// <inheritdoc />
    public override CustomFieldValues Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // A JSON null never reaches here: the serializer reads it as no instance, which a request means as "not sent".
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("The custom field values are not a JSON object.");

        using var document = JsonDocument.ParseValue(ref reader);
        return CustomFieldValues.Parse(document.RootElement.GetRawText());
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, CustomFieldValues value, JsonSerializerOptions options)
    {
        Ensure.Ensure.ThrowIfNull(writer);
        Ensure.Ensure.ThrowIfNull(value);
        writer.WriteStartObject();
        foreach (var (key, element) in value)
        {
            writer.WritePropertyName(key);
            element.WriteTo(writer);
        }

        writer.WriteEndObject();
    }
}
