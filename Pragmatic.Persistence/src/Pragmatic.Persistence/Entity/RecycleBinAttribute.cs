namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Gives a boundary a recycle bin: one place that lists what was deleted across its
///     <c>[SoftDelete]</c> entities, restores a row from there, and deletes for good what has stayed
///     deleted longer than <see cref="RetentionDays" />.
/// </summary>
/// <remarks>
///     <para>
///         Placed on the <c>[Boundary]</c> class. The generator then emits, for that boundary:
///         <list type="bullet">
///             <item><description>
///                 <c>GET /api/{boundary}/recycle-bin</c>: the deleted rows of every soft-deletable entity of the boundary,
///                 newest first, filtered by type and period, paged. A type is listed only to a caller who may read it
///                 (<c>{boundary}.{entity}.read</c>), and a row whose parent is still deleted is left out: it comes back with
///                 its parent.
///             </description></item>
///             <item><description>
///                 <c>POST /api/{boundary}/recycle-bin/{type}/{id}/restore</c>: the restore the boundary already has for that
///                 type, a <c>[Resource]</c> restore or a <c>MutationMode.Restore</c> mutation, with its permission and its
///                 refusals. A type with neither is listed with <c>Restorable = false</c>, and PRAG2613 names it.
///             </description></item>
///             <item><description>
///                 With <see cref="RetentionDays" /> above zero, a recurring job that deletes for good the rows deleted more
///                 than that many days ago.
///             </description></item>
///         </list>
///     </para>
///     <para>
///         The retention can be changed without a build: <c>Pragmatic:RecycleBin:{Boundary}:RetentionDays</c> in the
///         configuration replaces the value written here, and <c>0</c> there stops the purge.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RecycleBinAttribute : Attribute
{
    /// <summary>
    ///     How many days a deleted row stays in the bin before the purge deletes it for good. Zero, the default, keeps it
    ///     until someone restores it: no purge job is generated.
    /// </summary>
    public int RetentionDays { get; set; }

    /// <summary>The schedule of the purge job, as a cron expression. Default: every day at 03:00.</summary>
    public string PurgeCron { get; set; } = "0 3 * * *";
}
