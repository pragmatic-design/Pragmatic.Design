using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Sql.Conversion;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     How the Sql engine stores a row's custom field values: the JSON object <see cref="CustomFieldValues.ToJson" /> writes, cast to
///     <c>jsonb</c> on PostgreSQL. A JSON column, so a shaped read addresses a field as <c>CustomFields.key</c>. The generator gives it to the
///     <c>CustomFields</c> member of every <c>[HasCustomFields]</c> entity the engine persists; nothing names it by hand.
/// </summary>
public sealed class SqlCustomFieldValues : ISqlConverter<CustomFieldValues, string>
{
    /// <inheritdoc />
    public static string ToStore(CustomFieldValues value) => value.ToJson();

    /// <inheritdoc />
    public static CustomFieldValues FromStore(string value) => CustomFieldValues.Parse(value);
}
