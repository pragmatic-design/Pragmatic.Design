namespace Pragmatic.Persistence.Interchange;

/// <summary>What an import did, row by row, or in a dry run what it would do.</summary>
/// <param name="DryRun">Whether nothing was written.</param>
/// <param name="UnknownColumns">The headers that name no member: reported, and their cells not read.</param>
/// <param name="Rows">Each row's outcome, in the file's order.</param>
public sealed record ImportReport(bool DryRun, IReadOnlyList<string> UnknownColumns, IReadOnlyList<ImportRowResult> Rows)
{
    /// <summary>The rows created, or that would be.</summary>
    public int Created => Rows.Count(r => r.Outcome == ImportRowOutcome.Created);

    /// <summary>The rows that changed a record, or would.</summary>
    public int Updated => Rows.Count(r => r.Outcome == ImportRowOutcome.Updated);

    /// <summary>The rows refused.</summary>
    public int Refused => Rows.Count(r => r.Outcome == ImportRowOutcome.Refused);
}
