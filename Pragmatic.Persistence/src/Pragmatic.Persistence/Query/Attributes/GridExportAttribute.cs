using Pragmatic.Persistence.Interchange;

namespace Pragmatic.Persistence.Query.Attributes;

/// <summary>
///     Exports the rows a grid selects as a file: the same columns, filter, sort and visibility as the grid's own read, every row rather
///     than a page, up to <see cref="MaxRows" />.
/// </summary>
/// <remarks>
///     <para>
///         Declared beside <see cref="GridAdapterAttribute{TEntity}" /> on the same class, so what a file holds is what the grid shows: a
///         column the adapter leaves out (<see cref="GridExcludeAttribute" />) is not in the file either. The generator writes an
///         <c>ExportAsync</c> on the class, an <c>Export{Entity}Action</c> behind <c>POST /api/{boundary}/{entities}/export?format=…</c>, and
///         the entity's <c>Export</c> permission that guards it.
///     </para>
///     <para>
///         The export reads through the entity's repository, a page at a time, so it answers on every engine and inside the caller's
///         filters (tenant, soft delete, ownership). A selection of more than <see cref="MaxRows" /> rows is refused rather than cut short:
///         a file that silently stops is worse than none.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class GridExportAttribute(InterchangeFormat formats) : Attribute
{
    /// <summary>The formats the export answers in.</summary>
    public InterchangeFormat Formats { get; } = formats;

    /// <summary>The most rows one export writes; a selection larger than this is refused.</summary>
    public int MaxRows { get; set; } = 10_000;
}
