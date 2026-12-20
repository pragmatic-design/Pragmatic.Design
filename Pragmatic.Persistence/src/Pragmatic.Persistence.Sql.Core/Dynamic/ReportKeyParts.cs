namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     The parts of a <see cref="Pragmatic.Persistence.Expressions.ReportKey" /> a GroupBy builds member by member, with the column each one
///     reads when it is a column of the row (null for a computed part, a date's bucket): the Select into a report row reads a part through its
///     column's reader, so an enum, a Guid or a boolean comes back as the row holds it.
/// </summary>
internal sealed class ReportKeyParts(int capacity) : List<(string Name, string Column)>(capacity)
{
    public List<Schema.SqlColumn?> Columns { get; } = new(capacity);
}
