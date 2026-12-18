using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     The custom field values of one row: a JSON object keyed by the field's id, stored in one column. What a value must be comes from the
///     field's definition (<see cref="CustomFieldKind" />), checked when the row is saved.
/// </summary>
/// <remarks>
///     A null value is no value: <see cref="Set" /> with one removes the key, and a stored null reads as absent. Values are kept as cloned
///     <see cref="JsonElement" />s, so they outlive the document they were read from. Two instances are equal when they hold the same keys with
///     the same JSON values, which is what the engines compare to tell a changed row from an unchanged one.
/// </remarks>
[System.Text.Json.Serialization.JsonConverter(typeof(CustomFieldValuesJsonConverter))]
public sealed class CustomFieldValues : IReadOnlyDictionary<string, JsonElement>, IEquatable<CustomFieldValues>
{
    // Readable non-ASCII text in the column; the column is read by the database and the application, never embedded in a page.
    private static readonly JsonWriterOptions s_writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SortedDictionary<string, JsonElement> _values = new(StringComparer.Ordinal);

    /// <summary>The values a column holds: null, empty or <c>{}</c> is none. Throws <see cref="JsonException" /> for text that is not an object.</summary>
    public static CustomFieldValues Parse(string? json)
    {
        var values = new CustomFieldValues();
        if (string.IsNullOrWhiteSpace(json))
            return values;

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("The custom field values are not a JSON object.");
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Null)
                values._values[property.Name] = property.Value.Clone();
        }

        return values;
    }

    /// <summary>The column's text: a JSON object, keys in ordinal order.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, s_writer))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in _values)
            {
                writer.WritePropertyName(key);
                value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>Sets a field's value, or removes it when <paramref name="value" /> is null or a JSON null.</summary>
    public void Set(string fieldId, JsonElement? value)
    {
        Ensure.Ensure.ThrowIfNullOrWhiteSpace(fieldId);
        if (value is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            _values.Remove(fieldId);
        else
            _values[fieldId] = element.Clone();
    }

    /// <summary>Sets a <see cref="CustomFieldKind.Text" />, <see cref="CustomFieldKind.Choice" /> or <see cref="CustomFieldKind.Link" /> value.</summary>
    public void SetText(string fieldId, string? value) => Set(fieldId, value is null ? null : Element(w => w.WriteStringValue(value)));

    /// <summary>Sets a <see cref="CustomFieldKind.Number" /> value.</summary>
    public void SetNumber(string fieldId, decimal? value) => Set(fieldId, value is null ? null : Element(w => w.WriteNumberValue(value.Value)));

    /// <summary>Sets a <see cref="CustomFieldKind.Boolean" /> value.</summary>
    public void SetBoolean(string fieldId, bool? value) => Set(fieldId, value is null ? null : Element(w => w.WriteBooleanValue(value.Value)));

    private static JsonElement Element(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, s_writer))
            write(writer);
        using var document = JsonDocument.Parse(buffer.ToArray());
        return document.RootElement.Clone();
    }

    /// <summary>Sets a <see cref="CustomFieldKind.Date" /> value.</summary>
    public void SetDate(string fieldId, DateOnly? value)
        => SetText(fieldId, value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>Removes a field's value; false when the row held none.</summary>
    public bool Remove(string fieldId) => _values.Remove(fieldId);

    /// <summary>A copy that does not follow later changes to this one.</summary>
    public CustomFieldValues Clone()
    {
        var copy = new CustomFieldValues();
        foreach (var (key, value) in _values)
            copy._values[key] = value;
        return copy;
    }

    /// <summary>
    ///     A copy with <paramref name="changes" /> applied, as a write sends them: a key with a value sets it, a key with a JSON null removes it,
    ///     and a key left out keeps its value. A caller who cannot read a field leaves it out, and so cannot remove it by not knowing it is there.
    /// </summary>
    public CustomFieldValues With(IEnumerable<KeyValuePair<string, JsonElement>> changes)
    {
        Ensure.Ensure.ThrowIfNull(changes);
        var copy = Clone();
        foreach (var (key, value) in changes)
            copy.Set(key, value);
        return copy;
    }

    /// <summary>The values whose field <paramref name="keep" /> accepts, in a new instance.</summary>
    public CustomFieldValues Where(Func<string, bool> keep)
    {
        Ensure.Ensure.ThrowIfNull(keep);
        var kept = new CustomFieldValues();
        foreach (var (key, value) in _values)
        {
            if (keep(key))
                kept._values[key] = value;
        }

        return kept;
    }

    /// <inheritdoc />
    public JsonElement this[string key] => _values[key];

    /// <inheritdoc />
    public IEnumerable<string> Keys => _values.Keys;

    /// <inheritdoc />
    public IEnumerable<JsonElement> Values => _values.Values;

    /// <inheritdoc />
    public int Count => _values.Count;

    /// <inheritdoc />
    public bool ContainsKey(string key) => _values.ContainsKey(key);

    /// <inheritdoc />
    public bool TryGetValue(string key, [MaybeNullWhen(false)] out JsonElement value) => _values.TryGetValue(key, out value);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, JsonElement>> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public bool Equals(CustomFieldValues? other)
    {
        if (other is null || other.Count != Count)
            return false;
        foreach (var (key, value) in _values)
        {
            if (!other._values.TryGetValue(key, out var theirs) || !JsonElement.DeepEquals(value, theirs))
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is CustomFieldValues other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var key in _values.Keys)
            hash.Add(key, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString() => ToJson();
}
