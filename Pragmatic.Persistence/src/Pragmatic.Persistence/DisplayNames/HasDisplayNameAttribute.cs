namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     On an entity: it is shown by a name built from a pattern an administrator writes per tenant, entity type, category
///     (<see cref="ClassifiedByAttribute" />) and language, such as <c>@Code - @Customer.Name (@Year)</c>. The name is stored in the entity's
///     <c>DisplayName</c> column (<see cref="IHasDisplayName" />), so a grid sorts and filters on it like any column.
/// </summary>
/// <remarks>
///     <para>
///         A token names a member of the entity (<c>@Code</c>), a member of a direct parent (<c>@Customer.Name</c>), the count of a direct
///         child collection (<c>@Lines.Count</c>), or a custom field when the entity has them (<c>@{CustomFields.region}</c>). The generator
///         knows them at compile time; a pattern may use only those.
///     </para>
///     <para>
///         The name is computed in the database by one statement the generator writes: after the entity's own save, for every matching row
///         when a pattern changes (a job, in key ranges, with no row loaded into the application), and by a trigger when a parent a token reads
///         is changed, by the application or not.
///     </para>
///     <para>
///         Which pattern applies: the tenant's for the record's category, else the tenant's for the entity type, else <paramref name="pattern" />,
///         else the record's key. A token read in a language a parent has no translation for reads the host's default culture.
///     </para>
/// </remarks>
/// <param name="pattern">The pattern used when the tenant wrote none for the entity type; null for the record's key.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HasDisplayNameAttribute(string? pattern = null) : Attribute
{
    /// <summary>The pattern used when the tenant wrote none; null for the record's key.</summary>
    public string? Pattern { get; } = pattern;
}
