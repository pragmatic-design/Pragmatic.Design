namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Offers a member of an entity to the queries an administrator writes as data (<see cref="EnableReportQueriesAttribute" />): it may be
///     filtered on, grouped by and aggregated. A member the entity does not mark is refused when a query naming it is saved.
/// </summary>
/// <remarks>
///     <para>
///         On a property, the property itself. On the entity class, with <see cref="Path" />, a member the generator adds to the entity
///         (<c>[Reportable("CreatedAt")]</c> on an <c>[Auditable]</c> one), or a member of an entity the row refers to, one reference away
///         (<c>[Reportable("Customer.Country")]</c>): it is read through the reference, with the referenced entity's own filters, as any
///         navigation is. A collection is not a reference, and is refused at compile time.
///     </para>
///     <para>
///         The list is known at compile time: the generator writes the catalog a query is checked against, and the typed accessor each member is
///         read with, so nothing is resolved by name at runtime.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class ReportableAttribute : Attribute
{
    /// <summary>Offers the property it is on.</summary>
    public ReportableAttribute()
    {
    }

    /// <summary>Offers a member of the entity, or of a referenced entity as <c>Reference.Member</c>; on the entity class.</summary>
    /// <param name="path">The member, or the reference and the member separated by a dot.</param>
    public ReportableAttribute(string path) => Path = path;

    /// <summary>The member, or the reference and the member, when the attribute is on the class; null on a property.</summary>
    public string? Path { get; }

    /// <summary>The name a query uses; by default the property's name, or the path without its dot (<c>CustomerCountry</c>).</summary>
    public string? Name { get; init; }

    /// <summary>A permission the caller needs to name the member in a query; none by default, beyond the right to edit or run queries.</summary>
    public string? ReadPermission { get; init; }
}
