using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.OptionSets;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     A choice field's own options, in order, stored in one column of the definition as a JSON array
///     (<c>[{"key":"gold","label":{"en":"Gold"},"active":true}]</c>).
/// </summary>
/// <remarks>
///     A type of its own rather than a list, so that every engine stores it the same way through one pair of functions, as
///     <see cref="CustomFieldValues" /> is stored. Immutable: a definition's options change by assigning new ones, which is what the engines see
///     as a change.
/// </remarks>
[CollectionBuilder(typeof(CustomFieldOptions), nameof(Create))]
[System.Text.Json.Serialization.JsonConverter(typeof(CustomFieldOptionsJsonConverter))]
public sealed class CustomFieldOptions : IReadOnlyList<Option>, IEquatable<CustomFieldOptions>
{
    private static readonly JsonWriterOptions s_writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Option[] _options;

    /// <summary>No options: the field chooses from an option set, or is not a choice.</summary>
    public CustomFieldOptions() => _options = [];

    /// <summary>The given options, in order.</summary>
    public CustomFieldOptions(IEnumerable<Option> options) => _options = [.. options];

    /// <summary>The builder of a collection expression (<c>Options = [gold, silver]</c>).</summary>
    public static CustomFieldOptions Create(ReadOnlySpan<Option> options) => new(options.ToArray());

    /// <summary>The options a column holds: null or empty is none. Throws <see cref="JsonException" /> for text that is not an array of options.</summary>
    public static CustomFieldOptions Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new CustomFieldOptions();

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("The custom field options are not a JSON array.");

        var options = new List<Option>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            var key = element.GetProperty("key").GetString() ?? throw new JsonException("A custom field option has no key.");
            var label = element.TryGetProperty("label", out var text) && text.ValueKind == JsonValueKind.Object
                ? LocalizedString.FromJson(text.GetRawText())
                : new LocalizedString();
            var active = !element.TryGetProperty("active", out var state) || state.ValueKind != JsonValueKind.False;
            options.Add(new Option(key, label, active));
        }

        return new CustomFieldOptions(options);
    }

    /// <summary>The column's text: a JSON array, in order.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, s_writer))
        {
            writer.WriteStartArray();
            foreach (var option in _options)
            {
                writer.WriteStartObject();
                writer.WriteString("key", option.Key);
                writer.WriteStartObject("label");
                foreach (var translation in option.Label)
                    writer.WriteString(translation.Key, translation.Value);
                writer.WriteEndObject();
                writer.WriteBoolean("active", option.Active);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <inheritdoc />
    public Option this[int index] => _options[index];

    /// <inheritdoc />
    public int Count => _options.Length;

    /// <inheritdoc />
    public IEnumerator<Option> GetEnumerator() => ((IEnumerable<Option>)_options).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Equal when both hold the same options, in the same order, with the same labels.</summary>
    public bool Equals(CustomFieldOptions? other) => other is not null && ToJson() == other.ToJson();

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is CustomFieldOptions other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => ToJson().GetHashCode(StringComparison.Ordinal);

    /// <inheritdoc />
    public override string ToString() => ToJson();
}
