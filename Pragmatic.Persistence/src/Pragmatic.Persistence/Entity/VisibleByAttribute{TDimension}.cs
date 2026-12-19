namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Declares that the rows of the entity belong to a dimension (an organization, a site, a department), through the column
///     <paramref name="property" /> names, and that a caller sees only the rows of their own ids of it.
/// </summary>
/// <typeparam name="TDimension">The dimension: a class implementing <c>IVisibilityDimension&lt;TKey&gt;</c>.</typeparam>
/// <param name="property">The entity's column holding the row's id of the dimension, of the dimension's key type or its nullable.</param>
/// <remarks>
///     <para>
///         <b>A row with no value is everyone's.</b> When the column is nullable and empty, every caller who passes the entity's other
///         rules sees the row. A caller with no id of the dimension sees only those rows.
///     </para>
///     <para>
///         <b>Every query, every engine.</b> On EF Core the generated context installs it as a named model filter
///         (<c>VisibleBy:{dimension}</c>) that reads the caller per query, so it reaches the root of a query, an <c>Include</c>, a
///         projected collection, a count and a raw <c>Set&lt;T&gt;()</c>; the Sql and document engines compile it into each statement. The
///         predicate is the column against the caller's ids as one parameter, so an index on the column serves it.
///     </para>
///     <para>
///         <b>Writes are hidden as reads are.</b> An update or a delete loads the row through the same filtered query, so a row of another
///         site answers 404. The entity's <c>{boundary}.{entity}.view-all</c> permission lifts the rule, as it lifts ownership; so do the
///         elevated filter modes. Without an authenticated caller, in the ordinary mode, the rule fails closed unless
///         <c>QueryFilterOptions.FailClosedWhenAnonymous</c> is turned off.
///     </para>
///     <para>Repeatable: an entity of several dimensions sees the rows that pass all of them.</para>
/// </remarks>
/// <example>
///     <code>
/// [Entity]
/// [VisibleBy&lt;Organization&gt;(nameof(OrganizationId))]
/// [VisibleBy&lt;Site&gt;(nameof(SiteId))]
/// public partial class ServiceRequest : IEntity
/// {
///     public Guid OrganizationId { get; private set; }
///     public Guid? SiteId { get; private set; }
/// }
///     </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class VisibleByAttribute<TDimension>(string property) : Attribute
    where TDimension : class
{
    /// <summary>The column holding the row's id of the dimension.</summary>
    public string Property { get; } = property;
}
