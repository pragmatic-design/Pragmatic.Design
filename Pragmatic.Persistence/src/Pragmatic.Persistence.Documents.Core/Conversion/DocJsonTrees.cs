using System.Buffers;
using System.Globalization;
using System.Text.Json;
using Pragmatic.Persistence.Documents.Mongo.Bson;

namespace Pragmatic.Persistence.Documents.Conversion;

/// <summary>
///     A value that is a JSON tree in the application (a row's custom field values, a choice field's options) as a document holds it: on MongoDB
///     a subdocument or an array of native BSON values, so a query reads <c>CustomFields.&lt;id&gt;</c> as a string, a number or a boolean; on
///     Cosmos DB the JSON itself.
/// </summary>
/// <remarks>
///     A JSON number is a Decimal128 when it fits one, a double otherwise: the values a definition accepts are decimals, and a Decimal128 keeps
///     the digits written. A BSON type JSON has no form for (a date, an ObjectId written by another program) is left out of what is read back.
/// </remarks>
public static class DocJsonTrees
{
    /// <summary>An object of named JSON values as a subdocument; null as a BSON null.</summary>
    public static void WriteObject(BsonWriter w, string name, IEnumerable<KeyValuePair<string, JsonElement>>? values)
    {
        if (values is null)
        {
            w.WriteNull(name);
            return;
        }

        w.StartDocument(name);
        foreach (var (key, value) in values)
            WriteElement(w, key, value);
        w.EndDocument();
    }

    /// <summary>The JSON <paramref name="json" /> (an object or an array) as a subdocument or an array; null as a BSON null.</summary>
    public static void WriteJson(BsonWriter w, string name, string? json)
    {
        if (json is null)
        {
            w.WriteNull(name);
            return;
        }

        using var document = JsonDocument.Parse(json);
        WriteElement(w, name, document.RootElement);
    }

    /// <summary>A subdocument as the JSON text of an object.</summary>
    public static string ReadObject(ReadOnlySpan<byte> document) => Text(document, array: false);

    /// <summary>A BSON array as the JSON text of an array.</summary>
    public static string ReadArray(ReadOnlySpan<byte> array) => Text(array, array: true);

    /// <summary>An object of named JSON values as a JSON property; null as a JSON null.</summary>
    public static void WriteObject(Utf8JsonWriter w, string name, IEnumerable<KeyValuePair<string, JsonElement>>? values)
    {
        w.WritePropertyName(name);
        if (values is null)
        {
            w.WriteNullValue();
            return;
        }

        w.WriteStartObject();
        foreach (var (key, value) in values)
        {
            w.WritePropertyName(key);
            value.WriteTo(w);
        }

        w.WriteEndObject();
    }

    /// <summary>The JSON <paramref name="json" /> as a JSON property, as it is; null as a JSON null.</summary>
    public static void WriteJson(Utf8JsonWriter w, string name, string? json)
    {
        w.WritePropertyName(name);
        if (json is null)
            w.WriteNullValue();
        else
            w.WriteRawValue(json);
    }

    private static void WriteElement(BsonWriter w, string name, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                w.Write(name, value.GetString()!);
                break;
            case JsonValueKind.Number when value.TryGetDecimal(out var exact):
                w.Write(name, exact);
                break;
            case JsonValueKind.Number:
                w.Write(name, value.GetDouble());
                break;
            case JsonValueKind.True:
                w.Write(name, true);
                break;
            case JsonValueKind.False:
                w.Write(name, false);
                break;
            case JsonValueKind.Object:
                w.StartDocument(name);
                foreach (var property in value.EnumerateObject())
                    WriteElement(w, property.Name, property.Value);
                w.EndDocument();
                break;
            case JsonValueKind.Array:
                w.StartArray(name);
                var index = 0;
                foreach (var item in value.EnumerateArray())
                    WriteElement(w, (index++).ToString(CultureInfo.InvariantCulture), item);
                w.EndArray();
                break;
            default:
                w.WriteNull(name);
                break;
        }
    }

    private static string Text(ReadOnlySpan<byte> bson, bool array)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
            WriteContainer(writer, bson, array);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteContainer(Utf8JsonWriter w, ReadOnlySpan<byte> bson, bool array)
    {
        if (array)
            w.WriteStartArray();
        else
            w.WriteStartObject();
        var reader = new BsonReader(bson);
        while (reader.ReadElement(out var type, out var name))
        {
            if (!HasJsonForm(type))
            {
                reader.Skip();
                continue;
            }

            if (!array)
                w.WritePropertyName(name);
            switch (type)
            {
                case BsonType.String:
                    w.WriteStringValue(reader.ReadStringBytes());
                    break;
                case BsonType.Int32:
                    w.WriteNumberValue(reader.ReadInt32());
                    break;
                case BsonType.Int64:
                    w.WriteNumberValue(reader.ReadInt64());
                    break;
                case BsonType.Double:
                    w.WriteNumberValue(reader.ReadDouble());
                    break;
                case BsonType.Decimal128:
                    w.WriteNumberValue(reader.ReadDecimal());
                    break;
                case BsonType.Boolean:
                    w.WriteBooleanValue(reader.ReadBoolean());
                    break;
                case BsonType.Document:
                    WriteContainer(w, reader.ReadDocument(), array: false);
                    break;
                case BsonType.Array:
                    WriteContainer(w, reader.ReadDocument(), array: true);
                    break;
                default:
                    reader.Skip();
                    w.WriteNullValue();
                    break;
            }
        }

        if (array)
            w.WriteEndArray();
        else
            w.WriteEndObject();
    }

    private static bool HasJsonForm(BsonType type)
        => type is BsonType.String or BsonType.Int32 or BsonType.Int64 or BsonType.Double or BsonType.Decimal128 or BsonType.Boolean
            or BsonType.Document or BsonType.Array or BsonType.Null;
}
