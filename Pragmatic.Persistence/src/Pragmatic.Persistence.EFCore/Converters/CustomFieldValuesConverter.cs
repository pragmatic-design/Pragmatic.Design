using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.EFCore.Converters;

/// <summary>
///     Stores a <c>[HasCustomFields]</c> entity's values as the JSON object <see cref="CustomFieldValues.ToJson" /> writes, the same text the
///     Sql engine's <c>SqlCustomFieldValues</c> writes. The generated context maps <c>CustomFields</c> through it, with
///     <see cref="CustomFieldValuesComparer" />.
/// </summary>
public sealed class CustomFieldValuesConverter : ValueConverter<CustomFieldValues, string>
{
    /// <summary>Creates the converter.</summary>
    public CustomFieldValuesConverter()
        : base(values => values.ToJson(), json => CustomFieldValues.Parse(json))
    {
    }
}
