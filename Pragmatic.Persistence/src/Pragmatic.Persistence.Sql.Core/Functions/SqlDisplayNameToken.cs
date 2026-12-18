namespace Pragmatic.Persistence.Sql.Functions;

/// <summary>
///     A token a display name pattern may name, and where its value is: a column of the record (<see cref="Table" /> null), a column of the
///     direct parent the record's <see cref="ForeignKey" /> points at, or the count of the direct children whose <see cref="ForeignKey" /> points
///     at the record (<see cref="SqlDisplayNameTokenKind.Count" />).
/// </summary>
/// <remarks>Linked into Pragmatic.SourceGenerator as source, internal there, as <see cref="SqlDisplayName" /> is.</remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    sealed class SqlDisplayNameToken
{
    /// <param name="name">The token's name in a pattern, without <c>@</c>: <c>Code</c>, <c>Customer.Name</c>, <c>Lines.Count</c>.</param>
    /// <param name="kind">How the value is written.</param>
    /// <param name="column">The column read: the record's, or the parent's; unused for a count.</param>
    /// <param name="table">The parent's or the children's table; null for a column of the record.</param>
    /// <param name="key">The parent's key column; unused otherwise.</param>
    /// <param name="foreignKey">The record's column pointing at the parent, or the children's column pointing at the record.</param>
    public SqlDisplayNameToken(string name, SqlDisplayNameTokenKind kind, string column, string? table = null, string? key = null, string? foreignKey = null)
    {
        Name = name;
        Kind = kind;
        Column = column;
        Table = table;
        Key = key;
        ForeignKey = foreignKey;
    }

    /// <summary>The token's name in a pattern, without <c>@</c>.</summary>
    public string Name { get; }

    /// <summary>How the value is written.</summary>
    public SqlDisplayNameTokenKind Kind { get; }

    /// <summary>The column read: the record's, or the parent's.</summary>
    public string Column { get; }

    /// <summary>The parent's or the children's table; null for a column of the record.</summary>
    public string? Table { get; }

    /// <summary>The parent's key column.</summary>
    public string? Key { get; }

    /// <summary>The record's column pointing at the parent, or the children's column pointing at the record.</summary>
    public string? ForeignKey { get; }

    /// <summary>True for a column of the direct parent.</summary>
    public bool IsParent => Table is not null && Kind != SqlDisplayNameTokenKind.Count;
}
