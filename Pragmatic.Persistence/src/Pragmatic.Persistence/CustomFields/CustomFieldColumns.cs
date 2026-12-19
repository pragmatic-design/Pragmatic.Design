using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     The custom fields a grid may filter and sort on, as a generated grid adapter of a <c>[HasCustomFields]</c> entity takes them (#1135): a
///     field is named <c>customFields.&lt;id&gt;</c>, the path of its value in the entity's DTO, and is read as its definition's kind.
/// </summary>
/// <remarks>
///     Only the fields the caller may read belong here (<see cref="CustomFieldSources.ColumnsAsync" />): one it may not read is refused as a field
///     the grid does not have, so a request cannot tell it exists.
/// </remarks>
public sealed class CustomFieldColumns
{
    /// <summary>The prefix of a custom field's name in a grid request.</summary>
    public const string Prefix = "customFields.";

    private readonly Dictionary<string, CustomFieldDefinition> _fields = new(StringComparer.Ordinal);

    /// <summary>The columns of <paramref name="definitions" />.</summary>
    public CustomFieldColumns(IEnumerable<CustomFieldDefinition> definitions)
    {
        Ensure.Ensure.ThrowIfNull(definitions);
        foreach (var definition in definitions)
            _fields[definition.FieldId] = definition;
    }

    /// <summary>The fields, each once: the columns a grid export writes after the grid's own (#1142).</summary>
    public IReadOnlyCollection<CustomFieldDefinition> Definitions => _fields.Values;

    /// <summary>No custom field: every <c>customFields.&lt;id&gt;</c> is refused.</summary>
    public static CustomFieldColumns None { get; } = new([]);

    /// <summary>Whether <paramref name="field" /> names a custom field, known or not.</summary>
    public static bool Names(string field) => field is not null && field.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The field's definition; null when <paramref name="field" /> names no custom field of these.</summary>
    public CustomFieldDefinition? Find(string field)
        => Names(field) && _fields.TryGetValue(field[Prefix.Length..], out var definition) ? definition : null;

    /// <summary>How a value of <paramref name="kind" /> is compared in a database; null for a kind no grid compares (a translated text).</summary>
    public static JsonKeyKind? ReadOf(CustomFieldKind kind) => kind switch
    {
        CustomFieldKind.Number => JsonKeyKind.Number,
        CustomFieldKind.Boolean => JsonKeyKind.Boolean,
        CustomFieldKind.TranslatedText => null,
        _ => JsonKeyKind.Text, // Text, Choice, Link, and a Date, whose yyyy-MM-dd orders as its text does
    };
}
