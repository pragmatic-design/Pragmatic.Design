using Pragmatic.Identity;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>The fields a form shows one caller: the same rule the reads and the save apply, said in advance.</summary>
public static class CustomFieldForms
{
    /// <summary>
    ///     The fields of <paramref name="definitions" /> that <paramref name="caller" /> may read, in their order, each saying whether the caller
    ///     may write it. A field the caller may not read is left out, as the reads leave its value out (<see cref="CustomFieldReads" />).
    /// </summary>
    public static IReadOnlyList<CustomFieldFormField> For(IEnumerable<CustomFieldDefinition> definitions, ICurrentUser? caller)
    {
        Ensure.Ensure.ThrowIfNull(definitions);
        var fields = new List<CustomFieldFormField>();
        foreach (var definition in definitions.OrderBy(d => d.Order).ThenBy(d => d.FieldId, StringComparer.Ordinal))
        {
            if (!Holds(caller, definition.ReadPermission))
                continue;
            CustomFieldOptions active = [.. definition.Options.Where(o => o.Active)];
            fields.Add(new CustomFieldFormField(definition.FieldId, definition.Kind, definition.Label, definition.Required, active,
                definition.OptionSet, Holds(caller, definition.WritePermission)));
        }

        return fields;
    }

    private static bool Holds(ICurrentUser? caller, string? permission)
        => string.IsNullOrEmpty(permission) || caller?.Authorization.HasPermission(permission) == true;
}
