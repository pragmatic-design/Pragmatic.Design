namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Marks an entity whose records can be frozen: approved, signed or closed, and from then on not changed.
/// </summary>
/// <remarks>
///     <para>
///         The generator adds <c>IsFrozen</c>, <c>FrozenAt</c> and <c>FrozenBy</c> (<see cref="IFreezable" />), the permissions
///         <c>freeze</c>, <c>unfreeze</c> and <c>write-frozen</c>; on a <c>[Resource]</c> whose capabilities include
///         <c>ResourceCapabilities.Freeze</c>, the routes <c>POST {route}/{id}/freeze</c> and <c>/unfreeze</c>.
///     </para>
///     <para>
///         <b>The refusal is the save's</b>, on every engine, so it holds for every path a write takes: an update, a patch, a delete, a
///         nested write from a parent, an action or a job writing through a repository. A frozen record refuses every change but the
///         freeze itself and its members marked <see cref="EditableWhenFrozenAttribute" />, with <see cref="FrozenRecordError" />. The parts
///         of its aggregate (<c>[PartOf]</c>) and the children of its traits (comments, tags, attachments, notes) are frozen with it.
///     </para>
///     <para>
///         A caller holding <c>WriteFrozen</c> writes anyway, and the audit trail records that the bypass was used, in the save's
///         transaction. Without a trail in the boundary there is no bypass: a write past the freeze that leaves no trace is refused.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FreezableAttribute : Attribute;
