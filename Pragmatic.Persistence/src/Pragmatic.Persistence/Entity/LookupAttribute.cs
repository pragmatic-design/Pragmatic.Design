namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Marks an entity as a lookup table — small, cacheable, rarely changes.
///     The SG generates <c>ILookupCache&lt;T&gt;</c> registration and navigation
///     properties on consumer entities that have a <c>{TypeName}Id</c> FK.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LookupAttribute : Attribute
{
    /// <summary>
    ///     The <c>bool</c> property that says whether a row may still be chosen, as <c>nameof(Category.IsActive)</c>; null when every
    ///     row may. A row whose property is false stays readable, through the cache and on the rows that reference it, and a generated
    ///     mutation that sets a reference to it is refused with <c>validation.option.inactive</c>. A mutation that keeps the row a
    ///     reference already holds is not choosing it, and passes.
    /// </summary>
    public string? Active { get; init; }
}
