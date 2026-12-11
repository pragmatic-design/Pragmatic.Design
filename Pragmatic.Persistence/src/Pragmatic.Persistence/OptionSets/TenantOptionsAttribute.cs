namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     On a string member of an entity: its value is the key of an option in the named set, a list each tenant edits at runtime.
/// </summary>
/// <remarks>
///     <para>
///         The generator writes one option table per boundary, <c>{Boundary}Option</c>, holding every set its entities name: a row per
///         option, with its key, its label per language, whether it may still be chosen and its order. The rows belong to the tenant that
///         wrote them. With Actions and Endpoints referenced, it also writes the operations that manage them, under
///         <c>/api/{boundary}/options</c>, gated on <c>{boundary}.options.read</c> and <c>{boundary}.options.manage</c>.
///     </para>
///     <para>
///         A generated mutation that changes the member to a key the caller's tenant does not hold in the set is refused with
///         <c>validation.option.unknown</c>, and one that changes it to an inactive option with <c>validation.option.inactive</c>. A row
///         that already holds a key keeps it: only a change is judged.
///     </para>
/// </remarks>
/// <param name="set">The set's name, shared by every member that chooses from the same list (<c>"segment"</c>).</param>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class TenantOptionsAttribute(string set) : Attribute
{
    /// <summary>The set's name.</summary>
    public string Set { get; } = set;
}
