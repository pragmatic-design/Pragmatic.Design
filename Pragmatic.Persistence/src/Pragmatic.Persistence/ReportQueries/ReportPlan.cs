using System.Globalization;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     A report query checked against its entity's catalog: the columns it answers and its limit. The typed parts an engine runs are on
///     <see cref="ReportPlan{TEntity}" />.
/// </summary>
public abstract class ReportPlan
{
    private protected ReportPlan(IReportSource source, IReadOnlyList<ReportColumn> columns, IReadOnlyList<ReportField?> columnFields, int? limit)
    {
        Source = source;
        Columns = columns;
        ColumnFields = columnFields;
        Limit = limit;
    }

    /// <summary>The entity the query reads.</summary>
    public IReportSource Source { get; }

    /// <summary>The result's columns, the groups first.</summary>
    public IReadOnlyList<ReportColumn> Columns { get; }

    /// <summary>The query's own limit; null for the tenant's maximum.</summary>
    public int? Limit { get; }

    /// <summary>The member each column reads, for an enum's name; null for a count or a bucket.</summary>
    private IReadOnlyList<ReportField?> ColumnFields { get; }

    /// <summary>The rows an engine read, with each value as its column's type says: integers as <c>long</c>, numbers as <c>decimal</c>, an enum by its name.</summary>
    public IReadOnlyList<object?[]> Present(IReadOnlyList<ReportRow> rows)
    {
        Ensure.Ensure.ThrowIfNull(rows);
        var result = new List<object?[]>(rows.Count);
        foreach (var row in rows)
        {
            var values = new object?[Columns.Count];
            for (var i = 0; i < values.Length; i++)
                values[i] = Normalize(row[i], Columns[i].Type, ColumnFields[i]);
            result.Add(values);
        }

        return result;
    }

    // Each engine answers in its own types (a SQLite count is a long, an Oracle sum a decimal, a PostgreSQL bucket an int): the column's type is
    // what the caller was promised at publication, so the value is converted to it here, once.
    private static object? Normalize(object? value, string type, ReportField? field)
    {
        if (value is null or DBNull)
            return null;
        return type switch
        {
            "integer" => Convert.ToInt64(value, CultureInfo.InvariantCulture),
            "decimal" => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
            "boolean" => Convert.ToBoolean(value, CultureInfo.InvariantCulture),
            "guid" => value is Guid id ? id : Guid.Parse(Convert.ToString(value, CultureInfo.InvariantCulture)!),
            "text" when field?.EnumName is { } name => name(Convert.ToInt64(value, CultureInfo.InvariantCulture)),
            "text" => Convert.ToString(value, CultureInfo.InvariantCulture),
            _ => value,
        };
    }
}
