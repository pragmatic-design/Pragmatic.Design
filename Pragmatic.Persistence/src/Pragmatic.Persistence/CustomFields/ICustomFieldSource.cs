namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     Where a boundary's custom field definitions and option sets are read, for the caller's tenant: generated per boundary whose entities declare
///     <see cref="HasCustomFieldsAttribute" />, over the boundary's own repositories, so the read carries the tables' filters on every engine.
/// </summary>
public interface ICustomFieldSource
{
    /// <summary>The definitions of <paramref name="entityType" /> (its type's name), in their order.</summary>
    ValueTask<IReadOnlyList<CustomFieldDefinition>> DefinitionsAsync(string entityType, CancellationToken ct);

    /// <summary>
    ///     Whether the boundary's option set <paramref name="set" /> holds <paramref name="key" />: true when the option is active, false when it is
    ///     not, null when the set does not hold it or the boundary has no option sets.
    /// </summary>
    ValueTask<bool?> OptionAsync(string set, string key, CancellationToken ct);
}
