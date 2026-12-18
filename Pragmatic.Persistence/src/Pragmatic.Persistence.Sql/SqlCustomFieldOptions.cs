using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Sql.Conversion;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     How the Sql engine stores a custom field definition's own options: the JSON array <see cref="CustomFieldOptions.ToJson" /> writes. The
///     generator gives it to every <see cref="CustomFieldOptions" /> member the engine persists; nothing names it by hand.
/// </summary>
public sealed class SqlCustomFieldOptions : ISqlConverter<CustomFieldOptions, string>
{
    /// <inheritdoc />
    public static string ToStore(CustomFieldOptions value) => value.ToJson();

    /// <inheritdoc />
    public static CustomFieldOptions FromStore(string value) => CustomFieldOptions.Parse(value);
}
