using Pragmatic.Identity;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>What of a row's custom field values a caller may read.</summary>
public static class CustomFieldReads
{
    /// <summary>
    ///     The values <paramref name="caller" /> may read: those whose definition has no read permission or one the caller holds. A value with
    ///     no definition of the row's tenant is dropped too. A field left out is absent from the result, not null.
    /// </summary>
    public static CustomFieldValues ReadableBy(this CustomFieldValues values, IEnumerable<CustomFieldDefinitionBase> definitions, ICurrentUser? caller)
    {
        Ensure.Ensure.ThrowIfNull(values);
        Ensure.Ensure.ThrowIfNull(definitions);
        var readable = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrEmpty(definition.ReadPermission) || caller?.Authorization.HasPermission(definition.ReadPermission) == true)
                readable.Add(definition.FieldId);
        }

        return values.Where(readable.Contains);
    }
}
