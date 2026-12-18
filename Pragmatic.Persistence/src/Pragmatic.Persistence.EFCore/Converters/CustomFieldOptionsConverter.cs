using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.EFCore.Converters;

/// <summary>
///     Stores a custom field definition's own options as the JSON array <see cref="CustomFieldOptions.ToJson" /> writes, the same text the Sql
///     engine's <c>SqlCustomFieldOptions</c> writes. The options are immutable, so EF Core's default comparison by reference sees every change:
///     a new list is a new instance.
/// </summary>
public sealed class CustomFieldOptionsConverter : ValueConverter<CustomFieldOptions, string>
{
    /// <summary>Creates the converter.</summary>
    public CustomFieldOptionsConverter()
        : base(options => options.ToJson(), json => CustomFieldOptions.Parse(json))
    {
    }
}
